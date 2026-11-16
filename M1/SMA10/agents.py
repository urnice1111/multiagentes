from mesa.discrete_space import CellAgent

class Vacoom(CellAgent):
    def __init__(self, model, cell):
        super().__init__(model)
        self.cell = cell

    def move(self):
        self.cell = self.cell.neighborhood.select_random_cell()
        self.model.agents_movements += 1


    def step(self):
        if self.cell.dirty:
            # print(f"Cell cleaned at {self.cell.position}. I'm {self.unique_id} agent.")
            self.cell.dirty = False
            self.model.dirty_cells -= 1
            return
        self.move()