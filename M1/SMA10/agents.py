from mesa.discrete_space import CellAgent

class Vacoom(CellAgent):
    def __init__(self, model, cell):
        super().__init__(model)
        self.cell = cell

    def move(self):
        self.cell = self.cell.neighborhood.select_random_cell()

    def step(self):
        if self.cell.dirty:
            print(f"Cell cleaned at {self.cell.position}. I'm {self.unique_id} agent.")
            self.cell.dirty = 0
            return
        self.move()