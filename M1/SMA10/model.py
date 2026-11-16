from mesa.discrete_space import OrthogonalMooreGrid
from agents import Vacoom
import mesa

class Model(mesa.Model):
    def __init__(self, n_agents=10, n=5, m=5, d_p=0.3, rng=None):
        super().__init__(rng=rng)
        self.grid = OrthogonalMooreGrid((m, n), torus=False, random=self.random)

        self.grid.create_property_layer("dirty", default_value=0, dtype=int)
        for cell in self.grid.all_cells:
            cell.dirty = int(self.random.random() < d_p)

        Vacoom.create_agents(self, n_agents, [self.grid[(1, 1)]] * n_agents)

    def step(self):
        self.agents.shuffle_do("step")