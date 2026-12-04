import heapq
from collections import deque

from mesa.discrete_space import OrthogonalMooreGrid
from agents import Ambulance, Car, Motorcycle, Pedestrian
from combi_agent import Combi, CombiPassenger
import mesa

from itertools import count

# City map from the PDF: 38 columns x 54 rows, row 1 at the top.
#   #  building        M  median (camellón)     P  parking
#   ^ v < >  one-way road
#   - |      two-way road, one cell wide (horizontal / vertical)
#   *        any direction (in front of parkings 25, 35, 39, to reach the other lane)
CITY_MAP = """
####vvMM^^################vvvM^^^P####
####vvMM^^P###############vvvM^^^#####
####vvMM^^################vvv<^^^#####
####vvMM^^###############Pvvv>^^^#####
####vv--^^################vvvM^^^#####
###PvvMM^^#########-------vvvM^^^#####
####vvMM^^#########|######vvvM^^^#####
#P##vv<<^^-----####|P#####vvvM^^^#####
<<<<vv<<^^####|####|######vvvM^^^P####
<<<<vvMM^^P###|####|######vvvM^^^#####
MMMMvvMM^^####|P###|######vvvM^^^#####
MMMMvv>>^^----------------vvvM^^^<<<<<
>>>>vv>>^^####|####|##P###vvvM^^^>>>*>
>>>>vvMM^^####|####|######vvvM^^^###P#
####vvMM^^####|####|######vvv<^^^#####
####vvMM^^####|####|######vvv>^^^#####
###Pvv>>^^####|####|#####PvvvM^^^#####
####vvMM^^#P##|#P##|#P####vvvM^^^<<<<<
#P##vvMM^^<<<<<<<<<<<<<<<<vvvM^^^<<<<<
----vvMM^^<<<<<<<<<<<<<<<<vvvM^^^>>>>>
####vvMM^^>>>>>>>>>>>>>>>>vvvM^^^>>>>>
####vv<<^^>>>>>>>>>>>>>>>>vvvM^^^###P#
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
#####vvM^^----------------vvv>^^^<<<<<
#####vvM^^----------------vvv>^^^>>>*>
#####vvM^^#######P########vvv<^^^###P#
#####vvM^^################vvv<^^^#####
#####vvM^^P########|------vvvM^^^#####
####PvvM^^#########|------vvvM^^^#####
#####vvM^^#########|#P####vvvM^^^#####
#####vvM^^#########|#####PvvvM^^^#####
#####vvM^^----------######vvvM^^^#####
#####vvM^^################vvvM^^^#####
""".strip().splitlines()

LANE_DIVIDERS = [
    (20, 11, 26),   # centre street, between rows 20 and 21
    (19, 34, 38),   # east street, between rows 19 and 20
]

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


# Bus stops for the combis: stop number -> (column, row), on the curb lane of a one-way street.
BUS_STOPS = {
    1: (27, 8),     # east avenue, going down
    2: (27, 33),
    3: (33, 41),    # east avenue, going up
    4: (33, 15),
    5: (10, 40),    # west avenue, going up
    6: (10, 26),
    7: (10, 10),
    8: (16, 22),    # centre street, going east
    9: (22, 19),    # centre street, going west
}

# Combi lines: name -> stops in the order the combis visit them (each one is a loop).
COMBI_ROUTES = {
    "Oriente": [1, 2, 3, 4],
    "Poniente": [5, 6, 7],
    "Centro": [8, 2, 3, 4, 9],
}

ROAD_DIRECTIONS = {"^": "^", "v": "v", ">": ">", "<": "<", "-": "<>", "|": "^v", "*": "<>^v"}
MOVES = {"^": (0, 1), "v": (0, -1), ">": (1, 0), "<": (-1, 0)}
OPPOSITE = {"^": "v", "v": "^", ">": "<", "<": ">"}
CROSSING_COST = 5  # a pedestrian step on the road costs this many sidewalk steps
LANE_CHANGE_COST = 1.5  # a diagonal move; above 1 so vehicles don't weave across lanes
TURN_COST = 0.3         # extra cost when a vehicle changes its direction of travel
LANE_SETTLE_STEPS = 2   # straight cells to drive after a lane change before turning
EARLY_TURN_COST = 3     # extra cost for turning sooner than that

# Day mode: one step is one minute, so the reported minute is 0–59.
STEPS_PER_HOUR = 60
# Desired number of driving cars at each hour. Rush hour is 7:00 and 17:00.
CARS_BY_HOUR = (
    4, 2, 2, 2, 2, 6,          # 0–5
    14, 28, 22, 16, 14, 14,    # 6–11
    16, 14, 14, 16, 22, 28,    # 12–17
    18, 12, 8, 6, 4, 4,        # 18–23
)
MOTORCYCLES_BY_HOUR = (
    2, 1, 1, 1, 1, 2,          # 0–5
    4, 8, 6, 4, 4, 4,          # 6–11
    5, 4, 4, 5, 6, 8,          # 12–17
    6, 4, 3, 3, 2, 2,          # 18–23
)
PEDESTRIANS_BY_HOUR = (
    2, 1, 1, 1, 1, 2,          # 0–5
    6, 12, 10, 8, 8, 10,       # 6–11
    12, 10, 8, 8, 10, 12,      # 12–17
    10, 8, 6, 4, 3, 2,         # 18–23
)
COMBI_HOURS = (6, 22)   # combis run from 6:00 until 21:59


class CityModel(mesa.Model):
    """City grid with roads, sidewalks, parkings and traffic lights;
    cars, motorcycles, pedestrians, combis and ambulances."""
    def __init__(self, trips=100, pedestrians=0,
                 ambulances="27", combis=2, emergency_chance=0.02, assist_time=5,
                 communication=True, light_period=10, rng=None, debug_mode : bool = False,
                 motorcycles=0, car_routes="", motorcycle_routes="1-32, 15-4",
                 pedestrian_routes="3-20, 21-9, 30-16",
                 mode="sandbox", start_hour=7,
                 potholes=10, pothole_chance=0.05, rain_pothole_chance=0.4,
                 rain_chance=0.2, rain_min=10, rain_max=40, breakdown_time=10,
                 departures_per_step = 10, max_on_road = 0.25, keep_junctions_clear = True,
                 unstick_after = 30):
        """
        trips (cars) / motorcycles / pedestrians: number of agents with random origin
        and destination parkings (only pairs with a route between them).
        car_routes / motorcycle_routes / pedestrian_routes: extra agents with a fixed
        trip, as (origin, destination) parking pairs, in a list or as text like
        "1-23, 14-33". One agent per pair; they are created before the random ones.
        Motorcycles can ride between the lanes on roads with parallel lanes.
        ambulances: base parking of each ambulance, e.g. "27, 11".
        combis: number of combis, shared in turns among the lines in COMBI_ROUTES (max 9).
        emergency_chance: chance per step that a walking pedestrian has an emergency.
        assist_time: steps an ambulance spends assisting a pedestrian.
        communication: True = proposed scenario (cars yield to ambulances when asked,
        combis only stop when someone gets on or off),
        False = base scenario (no protocols).
        mode: "sandbox" finishes when every non-combi arrives; "day" runs a 24-hour
        clock (one step = one minute), keeps the cars, motorcycles and pedestrians near
        CARS_BY_HOUR, MOTORCYCLES_BY_HOUR and PEDESTRIANS_BY_HOUR, and runs the combis
        only during COMBI_HOURS. In day mode, the random counts and fixed routes of
        cars, motorcycles and pedestrians are ignored.
        start_hour: hour shown before the first step in day mode (clamped to 0–23).
        potholes: number of random road cells that are potholes ("baches"). A car or
        motorcycle that drives onto one breaks down with pothole_chance (or
        rain_pothole_chance while it rains) and stays there for breakdown_time steps.
        rain_chance: chance per dry step that it starts raining, for a random number of
        steps between rain_min and rain_max.
        """
        if mode not in ("sandbox", "day"):
            raise ValueError("mode must be sandbox or day")
        super().__init__(rng=rng)
        # Anti-gridlock rule (set departures_per_step = 0 for no limit)
        self.departures_per_step = departures_per_step
        self.departures_left = departures_per_step or float("inf")
        self.max_on_road = max_on_road  # share of road cells that may hold cars
        self.keep_junctions_clear = keep_junctions_clear
        self.unstick_after = unstick_after if unstick_after else float("inf")
        self.mode = mode
        self.start_hour = max(0, min(23, int(start_hour)))
        self.emergency_chance = emergency_chance
        self.communication = communication
        self.messages = []            # (step, sender, receiver, message), for debugging/reports
        self.emergencies = []         # one record per emergency, for the metrics
        self.crosswalks = {}          # road cell -> pedestrians crossing over it right now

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
        self.bus_stops = {n: self.grid[self.to_xy(c, r)] for n, (c, r) in BUS_STOPS.items()}
        self.parking_cells = set(self.parkings.values())

        # Sidewalks: the edge of every block, i.e. building cells next to a road.
        # Pedestrians walk on sidewalks, medians and parkings, and cross the road.
        self.sidewalks = {
            pos for pos in self.buildings
            if any(n.coordinate in self.roads for n in self.grid[pos].connections.values())
        }
        self.walkable = self.sidewalks | self.medians | {c.coordinate for c in self.parking_cells}

        # Junctions: road cells where horizontal and vertical traffic meet
        self.junctions = set()
        for pos, dirs in self.roads.items():
            cell = self.grid[pos]
            around = dirs + "".join(self.roads.get(n.coordinate, "")
                                    for n in (cell.connections.get(o) for o in MOVES.values())
                                    if n is not None)
            if any(d in around for d in "<>") and any(d in around for d in "^v"):
                self.junctions.add(cell)

        # Traffic lights: (x, y) -> True if green
        self.lights = {}
        for cells, green in TRAFFIC_LIGHTS:
            for col, row in cells:
                self.lights[self.to_xy(col, row)] = green
        self.light_period = light_period

        # Potholes and rain
        candidates = sorted(set(self.roads) - set(self.lights))
        self.potholes = set(self.random.sample(candidates, min(int(potholes), len(candidates))))
        self.pothole_chance = pothole_chance
        self.rain_pothole_chance = rain_pothole_chance
        self.rain_chance = rain_chance
        self.rain_min, self.rain_max = rain_min, max(rain_min, rain_max)
        self.breakdown_time = breakdown_time
        self.raining = False
        self.rain_left = 0
        self.pothole_hits = 0

        # Property layers, used by the visualization to draw the map
        for name in ("building", "sidewalk", "median", "parking", "bus_stop", "green_light",
                     "red_light", "pothole"):
            self.grid.create_property_layer(name, default_value=0, dtype=int)
        for pos in self.buildings:
            self.grid[pos].building = 1
        for pos in self.sidewalks:
            self.grid[pos].sidewalk = 1
        for pos in self.medians:
            self.grid[pos].median = 1
        for cell in self.parking_cells:
            cell.parking = 1
        for cell in self.bus_stops.values():
            cell.bus_stop = 1
        for pos in self.potholes:
            self.grid[pos].pothole = 1
        self.update_light_layers()

        # One agent per (origin parking, destination parking) pair
        self._can_drive, self._can_walk = {}, {}   # (origin, destination) -> route exists
        if self.mode == "sandbox":
            for origin, destination in self.make_trips(trips, car_routes, self.can_drive, "car"):
                try:
                    Car(self, self.parkings[origin], self.parkings[destination])
                except ValueError as e:
                    if debug_mode:
                        print(e)
            for origin, destination in self.make_trips(motorcycles, motorcycle_routes,
                                                       self.can_drive, "motorcycle"):
                Motorcycle(self, self.parkings[origin], self.parkings[destination])

        # Combis: shared in turns among the lines, each starting at a different stop
        self.n_combis = min(combis, len(BUS_STOPS))
        self.combis = []
        if self.combi_service:
            self._start_combis()
        self.waiting_at = {n: [] for n in BUS_STOPS}   # stop -> pedestrians waiting there
        self.stop_sidewalks = {n: self.next_to_stop(cell) for n, cell in self.bus_stops.items()}
        self.combi_trips = self.find_combi_trips()
        self.transfers = 0 # times a passenger changed combi line

        if self.mode == "sandbox":
            for origin, destination in self.make_trips(pedestrians, pedestrian_routes,
                                                       self.can_walk, "pedestrian"):
                CombiPassenger(self, self.parkings[origin], self.parkings[destination])
        if isinstance(ambulances, str):
            ambulances = [int(n) for n in ambulances.split(",") if n.strip()]
        self.service_area = self.find_service_area([self.parkings[b] for b in ambulances])
        for base in ambulances:
            Ambulance(self, self.parkings[base], assist_time)
        if self.mode == "day":
            self._balance_day_traffic()

    def _start_combis(self):
        self.combis = []
        used_stops = set()
        lines = list(COMBI_ROUTES.items())
        for i in range(self.n_combis):
            name, route = lines[i % len(lines)]
            # start at a stop of the line where no other combi starts
            free = [k for k in range(len(route)) if route[k] not in used_stops]
            if not free:
                continue
            k = free[0]
            used_stops.add(route[k])
            self.combis.append(Combi(self, route[k:] + route[:k], line=name))

    @property
    def combi_service(self):
        """Are the combis running? Always in sandbox, only during COMBI_HOURS in day mode."""
        if self.mode != "day":
            return True
        opens, closes = COMBI_HOURS
        return opens <= self.hour < closes

    @property
    def combi_routes(self):
        """Stop loops pedestrians can plan a ride on (none outside service hours)."""
        return [combi.route for combi in self.combis] if self.combi_service else []

    @property
    def hour(self):
        """0–23 in day mode, -1 in sandbox (so 0 is not read as midnight)."""
        if self.mode != "day":
            return -1
        return (self.start_hour + self.steps // STEPS_PER_HOUR) % 24

    @property
    def minute(self):
        """0–59 in day mode, -1 in sandbox."""
        if self.mode != "day":
            return -1
        return self.steps % STEPS_PER_HOUR

    @property
    def target_cars(self):
        """Driving cars wanted at this hour, or -1 in sandbox."""
        if self.mode != "day":
            return -1
        return CARS_BY_HOUR[self.hour]

    def _balance_day_traffic(self):
        """For cars, motorcycles and pedestrians: drop the ones reported last step, keep
        this step's arrivals, and start new random trips up to this hour's target.

        An arrival stays for one frame with arrived=True so a viewer can fade it out.
        Agents still travelling are left alone when the target falls.
        """
        for kind, by_hour, valid in ((Car, CARS_BY_HOUR, self.can_drive),
                                     (Motorcycle, MOTORCYCLES_BY_HOUR, self.can_drive),
                                     (CombiPassenger, PEDESTRIANS_BY_HOUR, self.can_walk)):
            travelling = 0
            for agent in list(self.agents_by_type.get(kind, ())):
                if getattr(agent, "reported_arrival", False):
                    agent.remove()
                elif agent.arrived:
                    agent.reported_arrival = True
                else:
                    travelling += 1
            while travelling < by_hour[self.hour]:
                origin, destination = self.random_trips(1, valid)[0]
                kind(self, self.parkings[origin], self.parkings[destination])
                travelling += 1

    def _update_combi_service(self):
        """Start the combis when service opens. After it closes, each combi takes no new
        passengers and leaves at the first stop it reaches empty (reported for one
        frame with arrived=True, like a car)."""
        if self.combi_service:
            if not self.combis:
                self._start_combis()
            return
        for combi in list(self.combis):
            if combi.arrived:
                combi.remove()
                self.combis.remove(combi)
            elif not combi.riders and combi.cell in self.bus_stops.values():
                combi.arrived = True
                combi.stop_timer = 0

    def make_trips(self, n, routes, valid, kind):
        """The fixed trips in routes (checked first), then n random trips."""
        fixed = self.parse_trips(routes)
        for origin, destination in fixed:
            for parking in (origin, destination):
                if parking not in PARKINGS:
                    raise ValueError(f"Parking {parking} does not exist (they go from "
                                     f"{min(PARKINGS)} to {max(PARKINGS)})")
            if not valid(origin, destination):
                raise ValueError(f"No {kind} route from parking {origin} to parking {destination}")
        return fixed + self.random_trips(int(n), valid)

    def random_trips(self, n, valid):
        """n random (origin, destination) parking pairs, origin != destination, keeping
        only pairs for which valid(origin, destination) is True. Pairs may repeat."""
        ids = list(PARKINGS)
        all_pairs = len(ids) * (len(ids) - 1)
        checked = set()
        trips = []
        while len(trips) < n:
            origin, destination = self.random.sample(ids, 2)
            checked.add((origin, destination))
            if valid(origin, destination):
                trips.append((origin, destination))
            elif not trips and len(checked) == all_pairs:
                raise ValueError("No pair of parkings has a route between them")
        return trips

    def can_drive(self, origin, destination):
        """Can a car or motorcycle drive from parking origin to parking destination?"""
        key = (origin, destination)
        if key not in self._can_drive:
            route = self.route_a_star(self.parkings[origin], self.parkings[destination])
            self._can_drive[key] = route is not None
        return self._can_drive[key]

    def can_walk(self, origin, destination):
        """Can a pedestrian walk from parking origin to parking destination?"""
        key = (origin, destination)
        if key not in self._can_walk:
            route = self.walk_route(self.parkings[origin], self.parkings[destination])
            self._can_walk[key] = route is not None
        return self._can_walk[key]

    @staticmethod
    def parse_trips(trips):
        """Accept [(1, 25), ...] or text like "1-25, 14-33"."""
        if not isinstance(trips, str):
            return [tuple(t) for t in trips]
        pairs = []
        for text in trips.split(","):
            if not text.strip():
                continue
            parts = text.split("-")
            if len(parts) != 2 or not all(p.strip().isdigit() for p in parts):
                raise ValueError(f"Can't read trip '{text.strip()}': write origin-destination, e.g. 1-23")
            pairs.append((int(parts[0]), int(parts[1])))
        return pairs

    def next_to_stop(self, stop):
        """The sidewalk (or parking) cell next to a bus stop, where pedestrians wait."""
        for offset in MOVES.values():
            cell = stop.connections.get(offset)
            if cell is not None and cell.coordinate in self.walkable:
                return cell
        raise ValueError(f"Bus stop {stop.coordinate} has no sidewalk next to it")

    def find_combi_trips(self, max_walk = 10):
        """Every way to travel by combi: one line, or two lines changing once.
        
        Returns (legs, walk) pairs: legs = [(board, alight), ...] and walk = cells to
        walk between the two lines (0 if they share the stop, at most max_walk).
        """
        lines = dict(list(COMBI_ROUTES.items())[:self.n_combis])    # lines that have combis
        trips = []
        for route in lines.values():
            for board in route:
                for alight in route:
                    if board != alight:
                        trips.append(([(board, alight)], 0))
        for line1, route1 in lines.items():
            for line2, route2 in lines.items():
                if line1 == line2:
                    continue
                for change_off in route1:
                    for change_on in route2:
                        walk = self.walk_route(self.stop_sidewalks[change_off],
                                               self.stop_sidewalks[change_on])
                        if walk is None or len(walk) > max_walk:
                            continue
                        for board in route1:
                            for alight in route2:
                                if board != change_off and alight != change_on and board != alight:
                                    trips.append(([(board, change_off), (change_on, alight)], len(walk)))
        return trips
    
    def to_xy(self, col, row):
        """PDF (column, row) -> grid (x, y), so the grid looks like the PDF when drawn."""
        return col - 1, self.height - row

    def update_light_layers(self):
        for pos, green in self.lights.items():
            self.grid[pos].green_light = int(green)
            self.grid[pos].red_light = int(not green)

    def pothole_risk(self):
        """Chance that a vehicle breaks down on a pothole right now."""
        return self.rain_pothole_chance if self.raining else self.pothole_chance

    def _update_rain(self):
        if self.raining:
            self.rain_left -= 1
            self.raining = self.rain_left > 0
        elif self.random.random() < self.rain_chance:
            self.raining = True
            self.rain_left = self.random.randint(self.rain_min, self.rain_max)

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

    def has_parallel_lane(self, cell):
        """Is there a lane going the same way right beside this one-way cell?"""
        here = self.roads.get(cell.coordinate, "")
        if len(here) != 1:
            return False
        dx, dy = MOVES[here]
        sides = (cell.connections.get(offset) for offset in ((dy, dx), (-dy, -dx)))
        return any(n is not None and self.roads.get(n.coordinate) == here for n in sides)

    def fits(self, cell, agents):
        """Can these agents be on this road cell at the same time?

        One vehicle always fits. Two fit only if they are a car and a motorcycle on a
        road with parallel lanes: the motorcycle rides between the lanes.
        """
        if len(agents) <= 1:
            return True
        if len(agents) > 2 or not all(isinstance(agent, Car) for agent in agents):
            return False
        motorcycles = sum(isinstance(agent, Motorcycle) for agent in agents)
        if any(isinstance(agent, Combi) for agent in agents):
            return False
        return motorcycles == 1 and self.has_parallel_lane(cell)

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

    def route_a_star(self, start, goal, avoid=()):
        """Cheapest list of cells from start to goal (start not included), or None.

        Lane changes (diagonal moves) and changes of direction cost extra, so cars
        keep their lane unless switching pays off, and turning soon after a lane change
        costs extra, so cars get into the right lane before the corner.
        A search state is (cell, last move, straight steps since the last lane change).
        """
        counter = count()
        start_state = (start, None, LANE_SETTLE_STEPS)
        g = {start_state: 0}
        came_from = {start_state: None}
        pq = [(self.get_heuristic(start, goal), 0, next(counter), start_state)]

        while pq:
            f, _, _, state = heapq.heappop(pq)
            cell, heading, settled = state
            forward = heading
            if heading and heading[0] and heading[1]:   # after a lane change, the lane's way
                forward = MOVES.get(self.roads.get(cell.coordinate))
            if f > g[state] + self.get_heuristic(cell, goal):
                continue  # stale entry, a cheaper way here was found
            if cell is goal:
                path = []
                while came_from[state] is not None:
                    path.append(state[0])
                    state = came_from[state]
                return path[::-1]

            for nxt in cell.neighborhood:
                if nxt in avoid or not self.can_move(cell, nxt, goal):
                    continue
                move = (nxt.coordinate[0] - cell.coordinate[0],
                        nxt.coordinate[1] - cell.coordinate[1])
                if move[0] and move[1]:
                    step, new_settled = LANE_CHANGE_COST, 0
                else:
                    step, new_settled = 1, min(settled + 1, LANE_SETTLE_STEPS)
                    if forward is not None and move != forward:
                        step += TURN_COST
                        if settled < LANE_SETTLE_STEPS:
                            step += EARLY_TURN_COST
                new_state = (nxt, move, new_settled)
                new_g = g[state] + step
                if new_g < g.get(new_state, float("inf")):
                    g[new_state] = new_g
                    came_from[new_state] = state
                    h = self.get_heuristic(nxt, goal)
                    heapq.heappush(pq, (new_g + h, h, next(counter), new_state))

        return None

    def get_heuristic(self, cell, goal) -> float:
        """Octile distance: admissible with straight = 1 and diagonal = LANE_CHANGE_COST."""
        dx = abs(cell.coordinate[0] - goal.coordinate[0])
        dy = abs(cell.coordinate[1] - goal.coordinate[1])
        return max(dx, dy) + (LANE_CHANGE_COST - 1) * min(dx, dy)

    def find_service_area(self, bases):
        """Road cells an ambulance can reach from every base and drive back from.

        Some one-way streets only lead off the map; an ambulance that went there
        could never return. Emergencies only happen next to the service area.
        """
        if not bases:
            return set()
        road_cells = [self.grid[pos] for pos in self.roads]
        forward = {c: [n for n in c.neighborhood if self.is_road(n) and self.can_move(c, n)]
                   for c in road_cells}
        backward = {c: [] for c in road_cells}
        for c, nexts in forward.items():
            for n in nexts:
                backward[n].append(c)

        def reach(starts, links):
            seen, queue = set(starts), deque(starts)
            while queue:
                for n in links[queue.popleft()]:
                    if n not in seen:
                        seen.add(n)
                        queue.append(n)
            return seen

        area = None
        for base in bases:
            exits = [n for n in base.neighborhood if self.is_road(n)]
            entries = [n for n in exits if self.can_move(n, base, goal=base)]
            cells = reach(exits, forward) & reach(entries, backward)
            round_trip = any(self.route_a_star(base, other) and self.route_a_star(other, base)
                             for other in self.parking_cells if other is not base)
            if not round_trip:
                number = {c: n for n, c in self.parkings.items()}[base]
                raise ValueError(f"An ambulance at parking {number} could never leave and come back")
            area = cells if area is None else area & cells
        return area

    def can_get_help(self, cell):
        """Is there a road cell next to this cell where an ambulance can stop?"""
        return any(n in self.service_area for n in
                   (cell.connections.get(o) for o in MOVES.values()) if n is not None)

    def send(self, sender, receiver, message):
        """Record a protocol message between two agents."""
        self.messages.append((self.steps, f"{type(sender).__name__} {sender.unique_id}",
                              f"{type(receiver).__name__} {receiver.unique_id}", message))

    def response_times(self):
        """Steps from each emergency call to the ambulance's arrival (answered emergencies)."""
        return [e["arrived"] - e["requested"] for e in self.emergencies if e["arrived"] is not None]

    def is_road(self, cell):
        return cell.coordinate in self.roads

    def walk_route(self, start, goal):
        """Cheapest walking path from start to goal (start not included), or None.

        Pedestrians move in 4 directions on sidewalks, medians and parkings. They may
        step onto the road only to cross it in a straight line, and road cells cost
        CROSSING_COST, so they walk around a block rather than along the street.
        """
        # A search state is (cell, direction it is crossing in, or None on a sidewalk)
        best = {(start, None): 0}
        came_from = {(start, None): None}
        heap = [(0, 0, start, None)]
        tie = 0
        while heap:
            cost, _, cell, crossing = heapq.heappop(heap)
            if cell is goal:
                path, state = [], (cell, crossing)
                while came_from[state] is not None:
                    path.append(state[0])
                    state = came_from[state]
                return path[::-1]
            if cost > best[(cell, crossing)]:
                continue
            for d, offset in MOVES.items():
                if crossing and d != crossing:
                    continue  # on the road: keep crossing straight
                nxt = cell.connections.get(offset)
                if nxt is None:
                    continue
                if self.is_road(nxt):
                    state, step_cost = (nxt, d), CROSSING_COST
                elif nxt.coordinate in self.walkable:
                    state, step_cost = (nxt, None), 1
                else:
                    continue
                if cost + step_cost < best.get(state, float("inf")):
                    best[state] = cost + step_cost
                    came_from[state] = (cell, crossing)
                    tie += 1
                    heapq.heappush(heap, (cost + step_cost, tie, *state))
        return None

    def step(self):
        """Update the rain, switch the lights every light_period steps, move everyone,
        stop when all arrived."""
        self._update_rain()
        self.departures_left = self.departures_per_step or float("inf")
        if self.max_on_road:        # metering: no new departures while the streets are full
            on_road = sum(1 for a in self.agents if isinstance(a, Car) and not a.arrived
                          and a.cell not in self.parking_cells)
            room = int(self.max_on_road * len(self.roads)) - on_road
            self.departures_left = max(0, min(self.departures_left, room))
        if self.steps % self.light_period == 0:
            for pos in self.lights:
                self.lights[pos] = not self.lights[pos]
            self.update_light_layers()

        self.agents.shuffle_do("step")

        if self.mode == "day":
            self._update_combi_service()
            self._balance_day_traffic()
            self.running = True
        elif all(agent.arrived for agent in self.agents if not isinstance(agent, Combi)):
            self.running = False