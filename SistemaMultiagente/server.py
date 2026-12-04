from flask import Flask, jsonify, request
from model import CityModel
from agents import Car, Pedestrian, Ambulance, Motorcycle

app = Flask(__name__)
model = CityModel()
current_mode = model.mode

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

@app.get("/steps")
def steps():
    global model, current_mode
    mode = request.args.get("mode", "sandbox")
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
