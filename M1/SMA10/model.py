from mesa.discrete_space import OrthogonalMooreGrid
from agents import Vacoom
import mesa

class Model(mesa.Model):
    def __init__(self, n_agents=10, n=50, m=50, d_p=0.3, rng=None):
        super().__init__(rng=rng)
        self.dirty_cells = 0
        self.agents_movements = 0

        self.grid = OrthogonalMooreGrid((m, n), torus=False, random=self.random)

        self.grid.create_property_layer("dirty", default_value=0, dtype=int)
        for cell in self.grid.all_cells:
            cell.dirty = int(self.random.random() < d_p)
            if cell.dirty:
                self.dirty_cells += 1

        self.initial_dirty_cells = self.dirty_cells

        Vacoom.create_agents(self, n_agents, [self.grid[(0, 0)]] * n_agents)

    def step(self):
        self.agents.shuffle_do("step")
        if self.dirty_cells == 0:
            self.running = False
            self.final_stats()

    def final_stats(self) -> tuple[int, float]:
        # print(f"Total movements: {self.agents_movements}")
        # print(f"Dirty cells cleaned: {self.initial_dirty_cells - self.dirty_cells}/{self.initial_dirty_cells}")

        return (self.agents_movements, (self.initial_dirty_cells - self.dirty_cells)/self.initial_dirty_cells)
