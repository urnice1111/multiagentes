from flask import Flask, jsonify, request
from model import CityModel, PARKINGS, BUS_STOPS
from agents import Car, Pedestrian, Ambulance, Motorcycle

app = Flask(__name__)
model = CityModel()
current_mode = model.mode


def can_be_base(m, number):
    """Can an ambulance leave parking number and come back to it?"""
    try:
        m.find_service_area([m.parkings[number]])
        return True
    except ValueError:
        return False


AMBULANCE_BASES = [n for n in sorted(PARKINGS) if can_be_base(model, n)]

def frame(m : CityModel) -> dict:
    def xy(a : dict):
        x, y = a.cell.coordinate
        return {"id": a.unique_id, "x": x, "y": y}
    return {
        "step": m.steps,
        "mode": m.mode,
        "hour": m.hour,
        "minute": m.minute,
        "target_cars": m.target_cars,

        "raining": m.raining,
        "rain_left": m.rain_left,
        "potholes": [{"x": x, "y": y} for x, y in sorted(m.potholes)],
        "cars": [xy(a) | {"arrived": a.arrived, "broken": a.broken_down > 0}
                 for a in m.agents_by_type.get(Car, [])],
        "pedestrians": [xy(a) | {"state": a.state, "arrived": a.arrived}
                        for a in m.agents.select(agent_type=Pedestrian)],
        "ambulances": [xy(a) | {"state": a.state} for a in m.agents_by_type.get(Ambulance, [])],
        "motorcycles": [xy(a) | {"arrived": a.arrived, "broken": a.broken_down > 0}
                        for a in m.agents_by_type.get(Motorcycle, [])],
        "combis": [xy(a) | {"passengers": len(a.riders), "stopped": a.stop_timer > 0,
                            "arrived": a.arrived}

            for a in m.combis],
        "combi_service": m.combi_service,
        "lights": [{"x": x, "y": y, "green": g} for (x, y), g in m.lights.items()],
    }

MAX_AGENTS = 500   # per type, so a typo cannot hang the server


def ambulance_bases(count):
    """count base parkings spread over the map, starting at 27 (the model's default),
    using only parkings an ambulance can leave and come back to."""
    ids = AMBULANCE_BASES
    start = ids.index(27)
    return [ids[(start + i * len(ids) // count) % len(ids)] for i in range(count)]


@app.route("/start", methods=["GET", "POST"])
def start():
    """Start a new simulation with the given number of agents of each type.

    Settings go in the URL, e.g. /start?cars=20&motorcycles=3&ambulances=2; all optional:
      cars, motorcycles, pedestrians   agents with random trips between parkings
                                       (ignored in day mode: the hour sets them)
      ambulances       number of ambulances, with their bases spread over the map
      ambulance_bases  base parkings instead of a count, e.g. 27,11
      combis           0 to 9, shared among the combi lines (at most one per bus stop)
      mode             sandbox (default) or day;  start_hour  0–23, day mode only
      communication    true (proposed scenario, default) or false (base scenario)
      seed             makes the run repeatable
    Returns the settings used and the first frame (step 0), before any step.
    """
    global model, current_mode
    params = request.args

    def count(name, default, high=MAX_AGENTS):
        value = params.get(name, default)
        try:
            value = int(value)
        except (TypeError, ValueError):
            raise ValueError(f"{name} must be a whole number")
        if not 0 <= value <= high:
            raise ValueError(f"{name} must be between 0 and {high}")
        return value

    try:
        mode = params.get("mode", "sandbox")
        if mode not in ("sandbox", "day"):
            raise ValueError("mode must be sandbox or day")
        communication = params.get("communication", "true").lower()
        if communication not in ("true", "false", "1", "0"):
            raise ValueError("communication must be true or false")
        communication = communication in ("true", "1")

        if "ambulance_bases" in params:
            try:
                bases = [int(b) for b in params["ambulance_bases"].split(",") if b.strip()]
            except ValueError:
                raise ValueError("ambulance_bases must be parking numbers like 27,11")
            missing = [b for b in bases if b not in PARKINGS]
            if missing:
                raise ValueError(f"Parking {missing[0]} does not exist (they go from "
                                 f"{min(PARKINGS)} to {max(PARKINGS)})")
        else:
            bases = ambulance_bases(count("ambulances", 1, high=len(AMBULANCE_BASES)))

        day = mode == "day"   # in day mode the hour sets cars, motorcycles and pedestrians
        settings = {
            "mode": mode,
            "cars": None if day else count("cars", 100),
            "motorcycles": None if day else count("motorcycles", 0),
            "pedestrians": None if day else count("pedestrians", 0),
            "combis": count("combis", 2, high=len(BUS_STOPS)),
            "ambulances": bases,
            "communication": bool(communication),
            "start_hour": count("start_hour", 7, high=23),
            "seed": None if params.get("seed") in (None, "") else count("seed", 0, high=2**31),
        }
        # No fixed routes: the counts above are exactly the agents that are created.
        new_model = CityModel(
            mode=mode, trips=settings["cars"] or 0, motorcycles=settings["motorcycles"] or 0,
            pedestrians=settings["pedestrians"] or 0, combis=settings["combis"],
            ambulances=bases, communication=settings["communication"],
            start_hour=settings["start_hour"], rng=settings["seed"],
            car_routes="", motorcycle_routes="", pedestrian_routes="",
        )
    except (TypeError, ValueError) as e:
        return jsonify(error=str(e)), 400

    model, current_mode = new_model, mode
    return jsonify(config=settings, running=model.running, frame=frame(model))


@app.get("/steps")
def steps():
    global model, current_mode
    mode = request.args.get("mode", current_mode)
    if mode not in ("sandbox", "day"):
        return jsonify(error="mode must be sandbox or day"), 400
    # A new model only when the mode changes, so agent ids survive repeated polls.
    if mode != current_mode:
        start_hour = request.args.get("start_hour", default=7, type=int)
        model = CityModel(mode=mode, start_hour=7 if start_hour is None else start_hour)
        current_mode = mode
    n = request.args.get("n", default=5, type=int)
    frames : list[dict]= []
    for _ in range(n):
        if not model.running:
            break
        model.step()
        frames.append(frame(model))
    return jsonify(running=model.running, frames=frames)

if __name__ == "__main__":
    app.run(port=5001,debug=False)
