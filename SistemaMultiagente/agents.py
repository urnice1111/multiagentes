from mesa.discrete_space import CellAgent

ONE_LANE_TWO_WAY = ("<>", "^v")


class Car(CellAgent):
    """Drives from its parking to its destination parking, following the model's route."""

    def __init__(self, model, cell, destination, patience=3):
        super().__init__(model)
        self.cell = cell
        self.destination = destination
        self.patience = patience      # steps to wait behind a car before looking for another way
        self.waiting = 0
        self.moves = 0

        self.path = model.route(cell, destination)
        if self.path is None:
            number = {c: n for n, c in model.parkings.items()}
            raise ValueError(
                f"No route from parking {number[cell]} to parking {number[destination]}"
            )
        self.arrived = not self.path

    def step(self):
        """Move one cell along the route unless a red light or another car is in the way."""
        if self.arrived:
            return

        nxt = self.path[0]

        # Red light: don't drive into it (a car already on a light cell may go on)
        if self.model.is_red(nxt) and self.cell.coordinate not in self.model.lights:
            return

        # Another car ahead, or one coming at us on a one-lane street: wait, then reroute
        if self.is_occupied(nxt) or self.oncoming_car():
            self.waiting += 1
            if self.waiting >= self.patience + self.random.randint(0, 2):
                self.reroute(avoid={nxt})
            return

        self.waiting = 0
        self.cell = nxt
        self.path.pop(0)
        self.moves += 1
        self.arrived = not self.path

    def is_occupied(self, cell):
        """Road cells fit one car, and cars stop for pedestrians; parkings fit any number."""
        if cell in self.model.parking_cells:
            return False
        return any(isinstance(agent, (Car, Pedestrian)) for agent in cell.agents)

    def oncoming_car(self):
        """Is a car driving toward us on the one-lane, two-way stretch ahead?

        Checks the stretch plus the cells where we enter and leave it, so two cars
        never meet head-on where there is no room to pass. Cars still in a parking
        don't count: they wait until the street is clear.
        """
        prev = self.cell
        in_stretch = False
        for i, cell in enumerate(self.path):
            one_lane = self.model.roads.get(cell.coordinate) in ONE_LANE_TWO_WAY
            if not one_lane and not in_stretch and i > 0:
                return False  # no one-lane stretch right ahead
            for agent in cell.agents:
                if (isinstance(agent, Car) and agent.path and agent.path[0] is prev
                        and agent.cell not in self.model.parking_cells):
                    return True
            if not one_lane and in_stretch:
                return False  # checked the cell where the stretch ends
            in_stretch = in_stretch or one_lane
            prev = cell
        return False

    def reroute(self, avoid):
        """Look for a route around the blocked cells; keep the old one if there is none."""
        new_path = self.model.route(self.cell, self.destination, avoid=avoid)
        if new_path:
            self.path = new_path
        self.waiting = 0


class Pedestrian(CellAgent):
    """Walks from its parking to its destination parking along sidewalks, crossing streets safely.

    States: "walking" on a sidewalk, "waiting" at the curb to cross, "crossing" the road,
    "arrived". Later states (at a combi stop, on a combi, emergency) can be added here.
    """

    def __init__(self, model, cell, destination, patience=10):
        super().__init__(model)
        self.cell = cell
        self.destination = destination
        self.patience = patience      # steps to wait for a gap before stepping out anyway
        self.waiting = 0
        self.moves = 0

        self.path = model.walk_route(cell, destination)
        if self.path is None:
            number = {c: n for n, c in model.parkings.items()}
            raise ValueError(
                f"No walking route from parking {number[cell]} to parking {number[destination]}"
            )
        self.arrived = not self.path
        self.state = "arrived" if self.arrived else "walking"

    def step(self):
        """Walk one cell; at the curb, wait until it is safe to cross."""
        if self.arrived:
            return

        nxt = self.path[0]
        on_road = self.model.is_road(self.cell)

        if self.model.is_road(nxt):
            # At the curb: only start crossing when it is safe
            if not on_road and not self.can_cross():
                self.state = "waiting"
                self.waiting += 1
                return
            # Already crossing: never step into a car
            if self.has_car(nxt):
                return

        self.waiting = 0
        self.cell = nxt
        self.path.pop(0)
        self.moves += 1
        self.arrived = not self.path
        if self.arrived:
            self.state = "arrived"
        else:
            self.state = "crossing" if self.model.is_road(nxt) else "walking"

    def crossing_cells(self):
        """The road cells of the crossing just ahead."""
        cells = []
        for cell in self.path:
            if not self.model.is_road(cell):
                break
            cells.append(cell)
        return cells

    def can_cross(self):
        crossing = self.crossing_cells()

        # Traffic light: pedestrians cross only while the cars have red
        if any(c.coordinate in self.model.lights and not self.model.is_red(c) for c in crossing):
            return False

        # No car on the crossing
        if any(self.has_car(c) for c in crossing):
            return False

        # No car about to drive onto it (after waiting long enough, step out anyway:
        # cars stop for pedestrians on the road)
        if self.waiting < self.patience:
            cells = set(crossing)
            for car in self.model.agents_by_type.get(Car, []):
                if car.path and car.path[0] in cells:
                    return False
        return True

    @staticmethod
    def has_car(cell):
        return any(isinstance(agent, Car) for agent in cell.agents)