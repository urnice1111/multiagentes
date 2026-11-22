from collections import deque

from mesa.discrete_space import OrthogonalMooreGrid
from car_agent import Car
import mesa

# City map from the PDF: 38 columns x 54 rows, row 1 at the top.
#   #  building        M  median (camellón)     P  parking
#   ^ v < >  one-way road
#   - |      two-way road, one cell wide (horizontal / vertical)
#   +        intersection: cars may turn any way
CITY_MAP = """
####vvMM^^################vvvM^^^P####
####vvMM^^P###############vvvM^^^#####
####vvMM^^################vvv<^^^#####
####vvMM^^###############Pvvv>^^^#####
####vv--^^################vvvM^^^#####
###PvvMM^^#########-------vvvM^^^#####
####vvMM^^#########|######vvvM^^^#####
#P##++<<++-----####|P#####vvvM^^^#####
<<<<++>>++####|####|######vvvM^^^P####
<<<<vvMM^^P###|####|######vvvM^^^#####
MMMMvvMM^^####|P###|######vvvM^^^#####
MMMM++<<++----------------vvvM^^^<<<<<
>>>>++>>++####|####|##P###vvvM^^^>>>+>
>>>>vvMM^^####|####|######vvvM^^^###P#
####vvMM^^####|####|######vvv<^^^#####
####vvMM^^####|####|######vvv>^^^#####
###Pvv--^^####|####|#####PvvvM^^^#####
####vvMM^^#P##|#P##|#P####vvvM^^^<<<<<
#P##vvMM++<<<<+<<<<+<<<<<<vvvM^^^<<<<<
----vvMM++<<<<+<<<<+<<<<<<vvvM^^^>>>>>
####vvMM++>>>>+>>>>+>>>>>>vvvM^^^>>>>>
####vv--++>>>>+>>>>+>>>>>>vvvM^^^###P#
####vvMM^^#P##|##P#|####P#vvvM^^^P####
####vvMM^^####|####|######vvvM^^^#####
####vvMM^^####|####|#####PvvvM^^^#####
####vvMM^^P###|####|######vvvM^^^#####
####vvMM^^####|####|######vvvM^^^#####
####vvvM^^####|####|######vvv<^^^#####
###PvvvM^^---------|######vvv>^^^#####
####vvvM^^######P##|######vvvM^^^#####
#####vvM^^#########|------vvvM^^^#####
#####vvM^^#########|######vvvM^^^#####
#####vvM^^#########|######vvvM^^^#####
#####vvM^^#########|P####PvvvM^^^#####
#####vvM^^P########|######vvvM^^^#####
#####vvM^^#########|######vvvM^^^#####
#####vvM^^####------------vvvM^^^#####
#####vvM^^###P|####|######vvvM^^^#####
#####vvM^^####|####|######vvvM^^^#####
#####vvM^^####|####|######vvvM^^^P####
#####vvM^^####|###P|#####PvvvM^^^#####
#####vvM^^####|####|######vvvM^^^#####
#####vvM^^####|####|######vvvM^^^#####
#####vvM^^####|####|######vvvM^^^#####
#####vvM^^<<<<+<<<<+<<<<<<+++<+++<<<<<
#####vvM^^>>>>+>>>>+>>>>>>+++>+++>>>+>
#####vvM^^#######P########vvv<^^^###P#
#####vvM^^################vvv>^^^#####
#####vvM^^P########+<<<<<<vvvM^^^#####
####PvvM^^#########+>+>>>>vvvM^^^#####
#####vvM^^#########|#P####vvvM^^^#####
#####vvM^^#########|#####PvvvM^^^#####
#####vvM^^----------######vvvM^^^#####
#####vvM^^################vvvM^^^#####
""".strip().splitlines()

# Parking number -> (column, row), using the numbers on the PDF map.
PARKINGS = {
    1: (4, 6),    2: (2, 8),    3: (4, 17),   4: (2, 19),   5: (4, 29),
    6: (5, 50),   7: (11, 2),   8: (11, 10),  9: (12, 18),  10: (12, 23),
    11: (11, 26), 12: (11, 35), 13: (11, 49), 14: (16, 11), 15: (17, 18),
    16: (18, 23), 17: (17, 30), 18: (14, 38), 19: (18, 47), 20: (21, 8),
    21: (23, 13), 22: (22, 18), 23: (21, 34), 24: (19, 41), 25: (22, 51),
    26: (26, 4),  27: (26, 17), 28: (25, 23), 29: (26, 25), 30: (26, 34),
    31: (26, 41), 32: (26, 52), 33: (34, 1),  34: (34, 9),  35: (37, 14),
    36: (37, 22), 37: (34, 23), 38: (34, 40), 39: (37, 47),
}

# Traffic lights: cells (column, row) and whether they start green (as in the PDF).
TRAFFIC_LIGHTS = [
    ([(5, 7), (6, 7)], True),
    ([(7, 8), (7, 9)], False),
    ([(8, 12), (8, 13)], False),
    ([(4, 13), (4, 14)], False),
    ([(9, 14), (10, 14)], True),
    ([(27, 18), (28, 18), (29, 18)], True),
    ([(5, 19), (6, 19)], True),
    ([(4, 20)], False),
    ([(26, 21), (26, 22)], False),
    ([(27, 44), (28, 44), (29, 44)], True),
    ([(26, 45), (26, 46)], False),
    ([(34, 45), (34, 46)], False),
    ([(26, 49), (26, 50)], False),
    ([(31, 49), (32, 49), (33, 49)], True),
]

ROAD_DIRECTIONS = {"^": "^", "v": "v", ">": ">", "<": "<", "-": "<>", "|": "^v", "+": "^v<>"}
MOVES = {"^": (0, 1), "v": (0, -1), ">": (1, 0), "<": (-1, 0)}
OPPOSITE = {"^": "v", "v": "^", ">": "<", "<": ">"}


class CityModel(mesa.Model):
    """City grid with roads, parkings and traffic lights. Cars are the only agents."""

    def __init__(self, trips="1-25, 14-33, 39-4", light_period=10, rng=None):
        """trips: (origin, destination) parking pairs, as a list or text like "1-25, 14-33"."""
        super().__init__(rng=rng)

        self.height = len(CITY_MAP)
        self.width = len(CITY_MAP[0])
        self.grid = OrthogonalMooreGrid((self.width, self.height), torus=False, random=self.random)

        # Read the map: (x, y) -> allowed directions, plus obstacles
        self.roads = {}
        self.buildings = set()
        self.medians = set()
        for row, line in enumerate(CITY_MAP, start=1):
            for col, char in enumerate(line, start=1):
                pos = self.to_xy(col, row)
                if char in ROAD_DIRECTIONS:
                    self.roads[pos] = ROAD_DIRECTIONS[char]
                elif char == "#":
                    self.buildings.add(pos)
                elif char == "M":
                    self.medians.add(pos)

        self.parkings = {n: self.grid[self.to_xy(c, r)] for n, (c, r) in PARKINGS.items()}
        self.parking_cells = set(self.parkings.values())

        # Traffic lights: (x, y) -> True if green
        self.lights = {}
        for cells, green in TRAFFIC_LIGHTS:
            for col, row in cells:
                self.lights[self.to_xy(col, row)] = green
        self.light_period = light_period

        # Property layers, used by the visualization to draw the map
        for name in ("building", "median", "parking", "green_light", "red_light"):
            self.grid.create_property_layer(name, default_value=0, dtype=int)
        for pos in self.buildings:
            self.grid[pos].building = 1
        for pos in self.medians:
            self.grid[pos].median = 1
        for cell in self.parking_cells:
            cell.parking = 1
        self.update_light_layers()

        # One car per trip: (origin parking, destination parking)
        if isinstance(trips, str):
            trips = [tuple(int(n) for n in t.split("-")) for t in trips.split(",") if t.strip()]
        for origin, destination in trips:
            Car(self, self.parkings[origin], self.parkings[destination])

    def to_xy(self, col, row):
        """PDF (column, row) -> grid (x, y), so the grid looks like the PDF when drawn."""
        return col - 1, self.height - row

    def update_light_layers(self):
        for pos, green in self.lights.items():
            self.grid[pos].green_light = int(green)
            self.grid[pos].red_light = int(not green)

    def is_red(self, cell):
        return self.lights.get(cell.coordinate) is False

    def can_move(self, a, b, goal=None):
        """Can a car drive from cell a to the neighbouring cell b?"""
        if b in self.parking_cells:
            return b is goal and a.coordinate in self.roads
        if b.coordinate not in self.roads:
            return False
        if a in self.parking_cells:
            return True

        here, there = self.roads[a.coordinate], self.roads[b.coordinate]
        dx = b.coordinate[0] - a.coordinate[0]
        dy = b.coordinate[1] - a.coordinate[1]

        if dx and dy:  # diagonal: lane change on a one-way road
            return len(here) == 1 and here == there and MOVES[here] in ((dx, 0), (0, dy))

        d = next(k for k, v in MOVES.items() if v == (dx, dy))
        against = lambda dirs: OPPOSITE[d] in dirs and d not in dirs
        return (d in here or d in there) and not against(here) and not against(there)

    def route(self, start, goal, avoid=()):
        """Shortest list of cells from start to goal (start not included), or None.

        avoid: cells to route around, e.g. a cell blocked by an oncoming car.
        """
        came_from = {start: None}
        queue = deque([start])
        while queue:
            cell = queue.popleft()
            if cell is goal:
                path = []
                while cell is not start:
                    path.append(cell)
                    cell = came_from[cell]
                return path[::-1]
            for nxt in cell.neighborhood:
                if nxt not in came_from and nxt not in avoid and self.can_move(cell, nxt, goal):
                    came_from[nxt] = cell
                    queue.append(nxt)
        return None

    def step(self):
        """Switch the lights every light_period steps, move the cars, stop when all arrived."""
        if self.steps % self.light_period == 0:
            for pos in self.lights:
                self.lights[pos] = not self.lights[pos]
            self.update_light_layers()

        self.agents.shuffle_do("step")

        if all(car.arrived for car in self.agents):
            self.running = False