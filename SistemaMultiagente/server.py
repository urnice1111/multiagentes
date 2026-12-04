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
                 for a in m.agents_by_type[Car]],
        "pedestrians": [xy(a) | {"state": a.state, "arrived": a.arrived}
                        for a in m.agents.select(agent_type=Pedestrian)],
        "ambulances": [xy(a) | {"state": a.state} for a in m.agents_by_type[Ambulance]],
        "motorcycles": [xy(a) | {"arrived": a.arrived, "broken": a.broken_down > 0}
                        for a in m.agents_by_type[Motorcycle]],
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

    Settings go in a JSON body (POST) or in the query string (GET); all are optional:
      cars, motorcycles, pedestrians   agents with random trips between parkings
                                       (cars are ignored in day mode: the hour sets them)
      ambulances   number of ambulances (bases spread over the map), or a list of
                   base parkings like [27, 11] or "27, 11"
      combis       0 to 4 (one per bus stop at most)
      mode         sandbox (default) or day;  start_hour  0–23, day mode only
      communication  true (proposed scenario, default) or false (base scenario)
      seed         makes the run repeatable
    Returns the settings used and the first frame (step 0), before any step.
    """
    global model, current_mode
    body = request.get_json(silent=True) or {}
    params = {**request.args.to_dict(), **body}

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
        communication = params.get("communication", True)
        if isinstance(communication, str):
            if communication.lower() not in ("true", "false", "1", "0"):
                raise ValueError("communication must be true or false")
            communication = communication.lower() in ("true", "1")

        ambulances = params.get("ambulances", 1)
        if isinstance(ambulances, str) and "," not in ambulances and ambulances.strip().isdigit():
            ambulances = int(ambulances)           # "2" from a query string is a count
        if isinstance(ambulances, int):
            if not 0 <= ambulances <= len(AMBULANCE_BASES):
                raise ValueError(f"ambulances must be between 0 and {len(AMBULANCE_BASES)}")
            bases = ambulance_bases(ambulances)
        else:
            if isinstance(ambulances, str):
                ambulances = ambulances.split(",")
            bases = [int(b) for b in ambulances if str(b).strip()]
            missing = [b for b in bases if b not in PARKINGS]
            if missing:
                raise ValueError(f"Parking {missing[0]} does not exist (they go from "
                                 f"{min(PARKINGS)} to {max(PARKINGS)})")

        settings = {
            "mode": mode,
            "cars": None if mode == "day" else count("cars", 100),   # day mode: the hour sets them
            "motorcycles": count("motorcycles", 0),
            "pedestrians": count("pedestrians", 0),
            "combis": count("combis", 2, high=len(BUS_STOPS)),
            "ambulances": bases,
            "communication": bool(communication),
            "start_hour": count("start_hour", 7, high=23),
            "seed": None if params.get("seed") in (None, "") else count("seed", 0, high=2**31),
        }
        # No fixed routes: the counts above are exactly the agents that are created.
        new_model = CityModel(
            mode=mode, trips=settings["cars"] or 0, motorcycles=settings["motorcycles"],
            pedestrians=settings["pedestrians"], combis=settings["combis"],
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
