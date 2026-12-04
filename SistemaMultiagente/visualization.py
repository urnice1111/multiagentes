import random

from matplotlib.collections import LineCollection
from matplotlib.patches import Rectangle

from model import CityModel, LANE_DIVIDERS, CITY_MAP
from agents import Ambulance, Car, Motorcycle
from combi_agent import Combi
from mesa.visualization import SolaraViz, SpaceRenderer
from mesa.visualization.components import AgentPortrayalStyle, PropertyLayerStyle

RAIN_DROPS = 250
_rain_random = random.Random()   # separate from the model's rng so drawing doesn't change the run

def draw_lane_dividers(ax):
    """Draw the thick black lines between opposite lanes, as on the PDF map."""
    height = len(CITY_MAP)
    for row, first_col, last_col in LANE_DIVIDERS:
        y = height - row - 0.5          # the edge between `row` and the row below it
        ax.hlines(y, first_col - 1.5, last_col - 0.5, colors="black", linewidth=3, zorder=1.5)


def draw_rain(ax, width, height):
    """A translucent blue veil over the map with short diagonal streaks."""
    ax.add_patch(Rectangle((-0.5, -0.5), width, height, color="steelblue",
                           alpha=0.25, zorder=5))
    streaks = []
    for _ in range(RAIN_DROPS):
        x = _rain_random.uniform(-0.5, width - 0.5)
        y = _rain_random.uniform(-0.5, height - 0.5)
        streaks.append([(x, y), (x - 0.4, y - 1.2)])
    ax.add_collection(LineCollection(streaks, colors="lightcyan", linewidths=0.8,
                                     alpha=0.8, zorder=5))


class CityRenderer(SpaceRenderer):
    """SpaceRenderer that also draws the lane dividers and the rain.

    SolaraViz erases everything drawn on the plot at every step and runs
    post_process only once, so lines drawn there vanish. It does redraw the
    property layers every step, so the extras are drawn right after them.
    """

    def __init__(self, model, *args, **kwargs):
        super().__init__(model, *args, **kwargs)
        self.model = model

    def draw_propertylayer(self, *args, **kwargs):
        result = super().draw_propertylayer(*args, **kwargs)
        draw_lane_dividers(self.canvas)
        if self.model.raining:
            draw_rain(self.canvas, self.model.width, self.model.height)
        return result

LINE_COLORS = {"Oriente": "mediumseagreen", "Poniente": "darkorange", "Centro": "royalblue"}

def agent_portrayal(agent):
    # Cars: orange circles. Pedestrians: pink squares. Gray once they reach their parking.
    # Ambulances: white crosses with a red edge. Pedestrians in an emergency: red squares.
    # Combis: big green squares, white edge while stopped.
    # Motorcycles: small purple diamonds, cyan while riding between lanes.
    # Cars and motorcycles broken down on a pothole: black with a red edge.
    if isinstance(agent, Car) and agent.broken_down > 0:
        marker, size = ("D", 14) if isinstance(agent, Motorcycle) else ("o", 30)
        return AgentPortrayalStyle(color="black", marker=marker, size=size, edgecolors="red",
                                   linewidths=1.5, zorder=4)
    if isinstance(agent, Ambulance):
        edge = "red" if agent.state in ("dispatched", "assisting") else "black"
        return AgentPortrayalStyle(color="white", marker="P", size=70, edgecolors=edge,
                                   linewidths=1.5, zorder=4)
    if isinstance(agent, Combi):
        edge = "white" if agent.stop_timer > 0 else "black"
        return AgentPortrayalStyle(color=LINE_COLORS.get(agent.line, "mediumseagreen"), marker="s", size=60, edgecolors=edge,
                                   linewidths=1.5, zorder=4)
    if isinstance(agent, Motorcycle):  # before Car: it is a subclass
        color = "tab:gray" if agent.arrived else "cyan" if agent.splitting else "purple"
        return AgentPortrayalStyle(color=color, marker="D", size=10, edgecolors="black",
                                   linewidths=0.5, zorder=3)
    if isinstance(agent, Car):
        color = "tab:gray" if agent.arrived else "tab:orange"
        return AgentPortrayalStyle(color=color, size=25, edgecolors="black", linewidths=0.5, zorder=2)
    if agent.state in ("emergency", "being_assisted"):
        return AgentPortrayalStyle(color="red", marker="s", size=30, edgecolors="black",
                                   linewidths=1, zorder=3)
    if agent.state == "waiting_combi":
        return AgentPortrayalStyle(color="cyan", marker="s", size=20, edgecolors="black",
                                    linewidths=0.8, zorder=3)
    color = "tab:gray" if agent.arrived else "deeppink"
    return AgentPortrayalStyle(color=color, marker="s", size=12, edgecolors="black",
                               linewidths=0.5, zorder=3)


LAYER_COLORS = {
    "building": "tab:blue",
    "sidewalk": "lightsteelblue",
    "median": "black",
    "parking": "gold",
    "bus_stop": "darkviolet",
    "green_light": "limegreen",
    "red_light": "red",
    "pothole": "saddlebrown",
}


def propertylayer_portrayal(layer):
    color = LAYER_COLORS.get(layer.name)
    if color is None:
        return None
    return PropertyLayerStyle(color=color, alpha=1.0, vmin=0, vmax=1, colorbar=False)


model_params = {
    "mode": {
        "type": "Select",
        "value": "sandbox",
        "values": ["sandbox", "day"],
        "label": "Mode",
    },
    "start_hour": {
        "type": "SliderInt",
        "value": 7,
        "min": 0,
        "max": 23,
        "step": 1,
        "label": "Day start hour",
    },
    "trips": {
        "type": "SliderInt",
        "value": 10,
        "min": 0,
        "max": 1000,
        "step": 1,
        "label": "Random car agents (sandbox only)",
    },
    "car_routes": {
        "type": "InputText",
        "value": "",
        "label": "Extra car trips, sandbox only (e.g. 1-23)",
    },
    "motorcycles": {
        "type": "SliderInt",
        "value": 0,
        "min": 0,
        "max": 100,
        "step": 1,
        "label": "Random motorcycle agents (sandbox only)",
    },
    "motorcycle_routes": {
        "type": "InputText",
        "value": "1-32, 15-4",
        "label": "Extra motorcycle trips, sandbox only (origin-destination parkings)",
    },
    "pedestrians": {
        "type": "SliderInt",
        "value": 0,
        "min": 0,
        "max": 100,
        "step": 1,
        "label": "Random pedestrian agents (sandbox only)",
    },
    "pedestrian_routes": {
        "type": "InputText",
        "value": "3-20, 21-9, 30-16",
        "label": "Extra pedestrian trips, sandbox only (origin-destination parkings)",
    },
    "ambulances": {
        "type": "InputText",
        "value": "27",
        "label": "Ambulance base parkings",
    },
    "combis":{
        "type": "SliderInt",
        "value": 2,
        "label": "Combis",
        "min": 0,
        "max": 9,
        "step": 1,
    },
    "emergency_chance": {
        "type": "SliderFloat",
        "value": 0.02,
        "label": "Emergency chance per walking step",
        "min": 0.0,
        "max": 0.1,
        "step": 0.005,
    },
    "communication": {
        "type": "Checkbox",
        "value": True,
        "label": "Right-of-way protocol (proposed scenario)",
    },
    "light_period": {
        "type": "SliderInt",
        "value": 10,
        "label": "Steps between light changes",
        "min": 2,
        "max": 30,
        "step": 1,
    },
    "potholes": {
        "type": "SliderInt",
        "value": 30,
        "label": "Potholes (baches)",
        "min": 0,
        "max": 200,
        "step": 1,
    },
    "rain_chance": {
        "type": "SliderFloat",
        "value": 0.02,
        "label": "Chance per step that it starts raining",
        "min": 0.0,
        "max": 0.2,
        "step": 0.005,
    },
    "rain_pothole_chance": {
        "type": "SliderFloat",
        "value": 0.4,
        "label": "Breakdown chance on a pothole while raining",
        "min": 0.0,
        "max": 1.0,
        "step": 0.05,
    },
}

model = CityModel(**{name: param["value"] for name, param in model_params.items()})


def post_process(ax):
    ax.set_aspect("equal")
    ax.figure.set_size_inches(6, 8)
    ax.figure.set_dpi(100)
    ax.set_xticks([])
    ax.set_yticks([])
    
renderer = CityRenderer(model=model, backend="matplotlib")
renderer.draw_structure(lw=1, ls="solid", color="black", alpha=0.1)
renderer.draw_propertylayer(propertylayer_portrayal)
renderer.draw_agents(agent_portrayal)
renderer.post_process = post_process


page = SolaraViz(
    model,
    renderer,
    model_params=model_params,
    name="City traffic",
)

