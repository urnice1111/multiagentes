# ----------------------------------------------------------
# M1. Actividad Agentes Aspiradoras
#
# Autores:
    # A01754754 Alexis Maximiliano Alva Martínez
    # A01777771 Néstor Daniel Huidobro Aguilar
# ----------------------------------------------------------
"""Comportamiento de los agentes aspiradores"""
from mesa.discrete_space import CellAgent

class RobotAgent(CellAgent):
    """Robot que aspira"""

    def __init__(self, model, cell):
        super().__init__(model)
        self.cell = cell
        self.movimientos = 0

    def limpiar_o_mover(self):
        """Limpia la celda actual o intenta moverse"""
        
        if self.cell.coordinate in self.model.celdas_sucias:
            self.model.celdas_sucias.remove(
                self.cell.coordinate
            )

        else:
            self.cell = self.cell.neighborhood.select_random_cell()
            self.movimientos += 1