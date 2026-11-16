from mesa.discrete_space import CellAgent

class Vacoom(CellAgent):
    def __init__(self, model, cell):
        super().__init__(model)
        self.cell = cell

    def move(self):
        self.cell = self.cell.neighborhood.select_random_cell()

    def step(self):
        if self.cell.dirty:
            self.cell.dirty = 0
            return
        self.move()