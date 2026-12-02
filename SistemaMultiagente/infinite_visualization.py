"""Endless version of the city simulation.

Every car, motorcycle or pedestrian that reaches its destination is replaced by a new
one of the same kind that leaves from that same parking to a new random destination,
so the number of agents stays the same and the simulation never stops.

Run with:  solara run infinite_visualization.py
"""
from mesa.visualization import SolaraViz

from agents import Car, Motorcycle
from combi_agent import CombiPassenger
from model import CityModel, PARKINGS
from visualization import (CityRenderer, agent_portrayal, model_params, post_process,
                           propertylayer_portrayal)

# This page keeps a fixed population. Day mode has its own lifecycle on visualization.py.
infinite_params = {
    name: param for name, param in model_params.items()
    if name not in ("mode", "start_hour")
}


class InfiniteCityModel(CityModel):
    """CityModel where arrived agents get replaced by new trips, forever.

    No __init__ of its own: SolaraViz reads the parameters from CityModel's signature.
    """

    trips_completed = 0     # agents that reached their destination so far

    def step(self):
        super().step()
        for agent in list(self.agents):
            if agent.arrived and type(agent) in (Car, Motorcycle, CombiPassenger):
                self.replace(agent)
        self.running = True

    def replace(self, agent):
        """Remove an arrived agent and start a new one of the same kind with a new trip."""
        kind = type(agent)
        valid = self.can_walk if kind is CombiPassenger else self.can_drive
        parking_number = {cell: n for n, cell in self.parkings.items()}
        origin, destination = self.new_trip(valid, parking_number.get(agent.cell))
        agent.remove()
        self.trips_completed += 1
        kind(self, self.parkings[origin], self.parkings[destination])

    def new_trip(self, valid, origin=None):
        """A random trip from origin if it can lead anywhere, else from a random parking.

        A pedestrian attended by an ambulance is not on a parking (origin None), and a
        car may arrive at a parking that cars can't leave; both start somewhere else.
        """
        if origin is not None:
            options = [d for d in PARKINGS if d != origin and valid(origin, d)]
            if options:
                return origin, self.random.choice(options)
        return self.random_trips(1, valid)[0]


model = InfiniteCityModel(**{name: param["value"] for name, param in infinite_params.items()})

renderer = CityRenderer(model=model, backend="matplotlib")
renderer.draw_structure(lw=1, ls="solid", color="black", alpha=0.1)
renderer.draw_propertylayer(propertylayer_portrayal)
renderer.draw_agents(agent_portrayal)
renderer.post_process = post_process

page = SolaraViz(
    model,
    renderer,
    model_params=infinite_params,
    name="City traffic (infinite)",
)
