from flask import Flask, jsonify, request
from model import CityModel
from agents import Car, Pedestrian, Ambulance, Motorcycle

app = Flask(__name__)
model = CityModel()

def frame(m : CityModel) -> dict:
    def xy(a : dict):
        x, y = a.cell.coordinate
        return {"id": a.unique_id, "x": x, "y": y}
    return {
        "step": m.steps,
        "cars": [xy(a) | {"arrived": a.arrived} for a in m.agents_by_type[Car]],
        "pedestrians": [xy(a) | {"state": a.state, "arrived": a.arrived}
                        for a in m.agents.select(agent_type=Pedestrian)],
        "ambulances": [xy(a) | {"state": a.state} for a in m.agents_by_type[Ambulance]],
        "motorcycles": [xy(a) | {"arrived": a.arrived} for a in m.agents_by_type[Motorcycle]],
        "combis": [xy(a) | {"passengers": len(a.riders), "stopped": a.stop_timer > 0}
            for a in m.combis],
        "lights": [{"x": x, "y": y, "green": g} for (x, y), g in m.lights.items()],
    }

@app.get("/steps")
def steps():
    n = request.args.get("n", default=5, type=int)
    frames : list[dict]= []
    for _ in range(n):
        if not model.running:
            break
        model.step()
        frames.append(frame(model))
    return jsonify(running=model.running, frames=frames)

if __name__ == "__main__":
    app.run(debug=False)