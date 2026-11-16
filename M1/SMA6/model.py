# ----------------------------------------------------------
# M1. Actividad Agentes Aspiradoras
#
# Authors:
# A01754754 Alexis Maximiliano Alva Martínez
# A01754717 Néstor Daniel Huidobro Aguilar
# ----------------------------------------------------------

"""Modelo de la habitación y simulación de limpieza."""

import mesa
from mesa.discrete_space import OrthogonalMooreGrid

from agents import RobotAgent


def porcentaje_limpio(model):
    """Calcula el porcentaje de celdas limpias."""
    celdas_limpias = (
        model.total_celdas - len(model.celdas_sucias)
    )
    return 100 * celdas_limpias / model.total_celdas


def total_movimientos(model):
    """Calcula los movimientos de todos los robots."""
    return model.agents.agg("movimientos", sum)


class ModeloLimpieza(mesa.Model):
    """Habitación con celdas sucias y robots aspiradores."""

    def __init__(
        self, ancho, alto, num_agentes,
        porcentaje_sucio, tiempo_maximo, rng=None
    ):
        super().__init__(rng=rng)

        if not 0 <= porcentaje_sucio <= 1:
            raise ValueError(
                "porcentaje_sucio debe estar entre 0 y 1"
            )

        self.ancho = ancho
        self.alto = alto
        self.num_agentes = num_agentes
        self.tiempo_maximo = tiempo_maximo
        self.total_celdas = ancho * alto

        self.grid = OrthogonalMooreGrid(
            (ancho, alto),
            torus=False,
            random=self.random
        )

        self.running = True

        # Generar las celdas sucias
        cantidad_sucias = round(
            porcentaje_sucio * self.total_celdas
        )

        celdas = self.random.sample(
            self.grid.all_cells.cells,
            cantidad_sucias
        )

        self.celdas_sucias = set()

        for celda in celdas:
            self.celdas_sucias.add(celda.coordinate)

        # Todos los robots comienzan en la primera celda
        RobotAgent.create_agents(
            self,
            self.num_agentes,
            [self.grid[(0, 0)]] * self.num_agentes
        )

        # Registrar estadísticas
        self.datacollector = mesa.DataCollector(
            model_reporters={
                "Porcentaje_limpio": porcentaje_limpio,
                "Movimientos": total_movimientos
            },
            agent_reporters={
                "Movimientos_agente": "movimientos"
            }
        )

    def step(self):
        """Ejecuta un paso de simulación."""

        self.agents.shuffle_do("limpiar_o_mover")

        self.datacollector.collect(self)

        if (
            len(self.celdas_sucias) == 0
            or self.steps >= self.tiempo_maximo
        ):
            self.running = False