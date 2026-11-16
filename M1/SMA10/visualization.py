from mesa.visualization import SolaraViz, SpaceRenderer
from mesa.visualization.components import AgentPortrayalStyle, PropertyLayerStyle
from model import Model

def agent_portrayal(agent):
    return AgentPortrayalStyle(color="tab:blue", size=50)


def propertylayer_portrayal(layer):
    if layer.name == "dirty":
        return PropertyLayerStyle(color="brown", alpha=0.6, colorbar=False)


model_params = {
    "n_agents": {"type": "SliderInt", "value": 10, "label": "Agents", "min": 1, "max": 100, "step": 1},
    "d_p": {"type": "SliderFloat", "value": 0.3, "label": "Dirty prob.", "min": 0.0, "max": 1.0, "step": 0.05},
    "n": 30,
    "m": 30,
}

model = Model()

def post_process(ax):
    ax.set_aspect("equal")
    ax.figure.set_size_inches(3.5, 3.5)
    ax.figure.set_dpi(100)
    ax.set_xticks([])
    ax.set_yticks([])

renderer = SpaceRenderer(model=model, backend="matplotlib")
renderer.draw_structure(lw=1, ls="solid", color="black", alpha=0.1)
renderer.draw_propertylayer(propertylayer_portrayal)
renderer.draw_agents(agent_portrayal)
renderer.post_process = post_process

print(renderer.canvas)


page = SolaraViz(
    model,
    renderer,
    model_params=model_params,
    name="Vacuum",
)