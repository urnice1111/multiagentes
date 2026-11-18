
from mesa.discrete_space import CellAgent


class Vacoom(CellAgent):
    """Vacuum agent that moves randomly and cleans dirty cells."""

    def __init__(self, model, cell):
        super().__init__(model)
        self.cell = cell

    def move(self):
        """Move to a random neighboring cell."""
        self.cell = self.cell.neighborhood.select_random_cell()
        self.model.agents_movements += 1

    def step(self):
        """Clean the current cell or move if it is already clean."""

        if self.cell.dirty:
            self.cell.dirty = False
            self.model.dirty_cells -= 1
            return

        self.move()
