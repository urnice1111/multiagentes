from model import CityModel
from agents import Car
from mesa.visualization import SolaraViz, SpaceRenderer
from mesa.visualization.components import AgentPortrayalStyle, PropertyLayerStyle


def agent_portrayal(agent):
    # Cars: orange circles. Pedestrians: pink squares. Gray once they reach their parking.
    if isinstance(agent, Car):
        color = "tab:gray" if agent.arrived else "tab:orange"
        return AgentPortrayalStyle(color=color, size=25, edgecolors="black", linewidths=0.5, zorder=2)
    color = "tab:gray" if agent.arrived else "deeppink"
    return AgentPortrayalStyle(color=color, marker="s", size=12, edgecolors="black",
                               linewidths=0.5, zorder=3)


LAYER_COLORS = {
    "building": "tab:blue",
    "sidewalk": "lightsteelblue",
    "median": "black",
    "parking": "gold",
    "green_light": "limegreen",
    "red_light": "red",
}


def propertylayer_portrayal(layer):
    color = LAYER_COLORS.get(layer.name)
    if color is None:
        return None
    return PropertyLayerStyle(color=color, alpha=1.0, vmin=0, vmax=1, colorbar=False)


model_params = {
    "trips": {
        "type": "InputText",
        "value": "1-25, 14-33, 39-4",
        "label": "Car trips (origin-destination parkings)",
    },
    "pedestrians": {
        "type": "InputText",
        "value": "3-20, 21-9, 30-16",
        "label": "Pedestrian trips (origin-destination parkings)",
    },
    "light_period": {
        "type": "SliderInt",
        "value": 10,
        "label": "Steps between light changes",
        "min": 2,
        "max": 30,
        "step": 1,
    },
}

model = CityModel()


def post_process(ax):
    ax.set_aspect("equal")
    ax.figure.set_size_inches(6, 8)
    ax.figure.set_dpi(100)
    ax.set_xticks([])
    ax.set_yticks([])


renderer = SpaceRenderer(model=model, backend="matplotlib")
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