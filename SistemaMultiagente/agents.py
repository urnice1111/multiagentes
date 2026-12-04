from mesa.discrete_space import CellAgent

ONE_LANE_TWO_WAY = ("<>", "^v")


class Car(CellAgent):
    """Drives from its parking to its destination parking, following the model's route."""

    pothole_immune = False
    staggered = True        # leaves its parking only when the model lets it (see departures)

    def __init__(self, model, cell, destination, patience=3):
        path = model.route_a_star(cell,destination)
        if path is None:
            number = {c: n for n, c in model.parkings.items()}
            raise ValueError(
                f"No route from parking {number[cell]} to parking {number[destination]}"
            )
        
        super().__init__(model)
        self.cell = cell
        self.destination = destination
        self.patience = patience      # steps to wait behind a car before looking for another way
        self.waiting = 0
        self.moves = 0
        self.pulled_over = 0          # steps left waiting aside after yielding to an ambulance
        self.broken_down = 0          # steps left stopped after hitting a pothole
        self.stalled = 0              # steps in a row without moving

        self.path = path
        self.arrived = not self.path

    def step(self):
        """Move one cell along the route unless a red light or another car is in the way."""
        if self.arrived:
            return
        if self.pulled_over > 0:      # stay aside while the ambulance goes by
            self.pulled_over -= 1
            return
        if self.broken_down > 0:      # stuck on the pothole
            self.broken_down -= 1
            return

        nxt = self.path[0]
        model = self.model

        # Staggered departures: only a few cars leave their parkings each step
        leaving = self.staggered and self.moves == 0 and self.cell in model.parking_cells
        if leaving and model.departures_left <= 0:
            return

        if self.must_stop_at(nxt):
            return

        # Another car ahead, one coming at us on a one-lane street, or a junction we
        # could not get out of ("don't block the box"): wait, then reroute
        if self.is_occupied(nxt) or self.oncoming_car() or self.would_block_junction(nxt):
            self.waiting += 1
            self.stalled += 1
            if self.back_off_head_on(nxt):      # face to face: one of the two backs off
                return
            if self.stalled >= model.unstick_after: # gridlock: try any other way
                self.reroute(avoid = set(self.path[:2]))
                self.stalled = 0
            elif self.waiting >= self.patience + self.random.randint(0, 2):
                self.reroute(avoid = {nxt})
            return

        if leaving:
            model.departures_left -= 1
        self.waiting = 0
        self.stalled = 0
        self.cell = nxt

        self.path.pop(0)
        self.moves += 1
        if not self.path:
            self.on_arrival()
        else:
            self.check_pothole()

    def back_off_head_on(self, nxt):
        """Two cars face to face, each wanting the other's cell: the one with the higher
        id moves to a free cell beside or behind it and plans again from there."""
        model = self.model
        other = next((a for a in nxt.agents if isinstance(a, Car) and a is not self), None)
        if (other is None or not other.path or other.path[0] is not self.cell
                or self.unique_id < other.unique_id or self.cell in model.parking_cells):
            return False
        for cell in self.cell.neighborhood:
            if (cell is nxt or not model.is_road(cell) or self.is_occupied(cell)
                    or not model.can_move(self.cell, cell)):
                continue
            path = model.route_a_star(cell, self.destination)
            if path is not None:
                self.cell, self.path = cell, path
                self.waiting = self.stalled = 0
                return True
        return False

    def would_block_junction(self, nxt):
        """Don't block the box: don't drive into a junction if the cell after it is taken,
        so we would have to stop in the middle of it. Already inside one: go on."""
        model = self.model
        if not model.keep_junctions_clear or nxt not in model.junctions:
            return False
        if self.cell in model.junctions or len(self.path) < 2:
            return False
        return self.is_occupied(self.path[1])

    def check_pothole(self):
        """On a pothole, maybe break down and stay here for the model's breakdown_time."""
        model = self.model
        if (not self.pothole_immune and self.cell.coordinate in model.potholes
                and self.random.random() < model.pothole_risk()):
            self.broken_down = model.breakdown_time
            model.pothole_hits += 1

    def must_stop_at(self, cell):
        """Red light: don't drive into it (a car already on a light cell may go on)."""
        return self.model.is_red(cell) and self.cell.coordinate not in self.model.lights

    def on_arrival(self):
        self.arrived = True

    def request_priority(self, ambulance):
        """Protocol: an ambulance asks this car for the right of way.

        The car looks at the road around it (Figure 2 of the proposal): if there is a
        free cell off the ambulance's way, it pulls over or changes lane and answers
        that it yields; otherwise it answers that it cannot move right now.
        """
        model = self.model
        model.send(ambulance, self, "request right of way")

        ambulance_way = {ambulance.cell, *ambulance.path[:3]}
        here = model.roads[self.cell.coordinate]
        options = []
        for cell in self.cell.neighborhood:
            if cell in ambulance_way or not model.is_road(cell) or self.is_occupied(cell):
                continue
            # a legal move, or a sideways shift to a lane going the same way
            if not (model.can_move(self.cell, cell) or model.roads[cell.coordinate] == here):
                continue
            new_path = model.route_a_star(cell, self.destination)
            if new_path is not None:
                options.append((len(new_path), cell, new_path))

        if not options:
            model.send(self, ambulance, "cannot move right now")
            return False

        _, cell, path = min(options, key=lambda option: option[0])
        self.cell, self.path = cell, path
        self.pulled_over = 2
        self.waiting = 0
        model.send(self, ambulance, "yielding")
        return True

    def is_occupied(self, cell):
        """Road cells fit one car (plus one motorcycle between lanes, see model.fits), and
        cars stop for pedestrians on the road or about to walk over that cell on their
        crossing; parkings fit any number."""
        if cell in self.model.parking_cells:
            return False
        if self.model.crosswalks.get(cell):
            return True
        others = [a for a in cell.agents
                  if isinstance(a, (Car, Pedestrian)) and a is not self]
        return not self.model.fits(cell, [*others, self])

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
        new_path = self.model.route_a_star(self.cell, self.destination, avoid=avoid)
        if new_path:
            self.path = new_path
        self.waiting = 0


class Pedestrian(CellAgent):
    """Walks from its parking to its destination parking along sidewalks, crossing streets safely.

    States: "walking" on a sidewalk, "waiting" at the curb to cross, "crossing" the road,
    "arrived". With a medical emergency: "emergency" (asking for or waiting for an
    ambulance), "being_assisted", and "attended" (done). Combi states can be added later.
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

        self.ambulance = None         # ambulance that confirmed it is coming
        self.emergency = None         # record of the emergency, for the metrics
        self.next_call = 0            # step to ask the ambulances again

    def step(self):
        """Walk one cell; at the curb, wait until it is safe to cross."""
        if self.arrived:
            return
        if self.state in ("emergency", "being_assisted"):
            # Wait on the sidewalk; if no ambulance was available, ask again later
            if self.ambulance is None and self.model.steps >= self.next_call:
                self.call_ambulance()
            return

        nxt = self.path[0]
        on_road = self.model.is_road(self.cell)

        if self.model.is_road(nxt):
            # At the curb: only start crossing when it is safe
            if not on_road:
                if not self.can_cross():
                    self.state = "waiting"
                    self.waiting += 1
                    return
                # Claim the crossing: cars won't drive onto these cells until we pass
                for cell in self.crossing_cells():
                    self.model.crosswalks[cell] = self.model.crosswalks.get(cell, 0) + 1
            # Already crossing: never step into a car
            if self.has_car(nxt):
                return

        if on_road:   # leaving this road cell: release it
            self.model.crosswalks[self.cell] -= 1
            if not self.model.crosswalks[self.cell]:
                del self.model.crosswalks[self.cell]
        self.waiting = 0
        self.cell = nxt
        self.path.pop(0)
        self.moves += 1
        self.arrived = not self.path
        if self.arrived:
            self.state = "arrived"
        elif self.model.is_road(nxt):
            self.state = "crossing"
        else:
            self.state = "walking"
            # Emergencies only start on a sidewalk or median, where it is safe to wait
            if (nxt not in self.model.parking_cells and self.model.can_get_help(nxt)
                    and self.random.random() < self.model.emergency_chance):
                self.start_emergency()

    # --- Medical assistance protocol (Figure 3 of the proposal) ---

    def start_emergency(self):
        self.state = "emergency"
        self.emergency = {"pedestrian": self.unique_id, "requested": self.model.steps,
                          "confirmed": None, "arrived": None, "ambulance": None}
        self.model.emergencies.append(self.emergency)
        self.call_ambulance()

    def call_ambulance(self):
        """Ask the ambulances, nearest first, until one confirms."""
        x, y = self.cell.coordinate
        ambulances = sorted(
            (a for a in self.model.agents if isinstance(a, Ambulance)),
            key=lambda a: abs(a.cell.coordinate[0] - x) + abs(a.cell.coordinate[1] - y),
        )
        for ambulance in ambulances:
            self.model.send(self, ambulance, "request medical assistance")
            if ambulance.request_assistance(self):
                self.ambulance = ambulance
                self.emergency["confirmed"] = self.model.steps
                self.emergency["ambulance"] = ambulance.unique_id
                return
        self.next_call = self.model.steps + 5   # wait for another unit

    def assistance_arrived(self):
        self.state = "being_assisted"
        self.emergency["arrived"] = self.model.steps

    def assistance_done(self):
        self.state = "attended"
        self.arrived = True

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
            for car in self.model.agents:
                if isinstance(car, Car) and car.path and car.path[0] in cells:
                    return False
        return True

    @staticmethod
    def has_car(cell):
        return any(isinstance(agent, Car) for agent in cell.agents)


class Ambulance(Car):
    """Waits at its base parking; goes to pedestrians who ask for medical assistance.

    States: "idle" at the base, "dispatched" (on its way, siren on), "assisting",
    and "returning" to the base (siren off, drives like a normal car).
    On a mission it may cross red lights (it still never drives into an occupied
    cell) and, in the proposed scenario, asks the cars ahead for the right of way.
    """

    pothole_immune = True
    staggered = False       # leaves its base as soon as it is called

    def __init__(self, model, base, assist_time=5):
        super().__init__(model, base, base)
        self.base = base
        self.assist_time = assist_time
        self.state = "idle"
        self.patient = None
        self.assist_left = 0

    def step(self):
        if self.state == "assisting":
            self.assist_left -= 1
            if self.assist_left <= 0:
                self.model.send(self, self.patient, "assistance finished")
                self.patient.assistance_done()
                self.patient = None
                self.go_to(self.base, "returning")
            return
        if self.state == "dispatched" and self.model.communication:
            self.ask_for_right_of_way()
        super().step()

    def must_stop_at(self, cell):
        if self.state == "dispatched":
            return False          # siren on: may cross on red
        return super().must_stop_at(cell)

    def ask_for_right_of_way(self):
        """Protocol (Figure 2): ask each car on the next cells of the route to clear the way."""
        for cell in self.path[:2]:
            if cell in self.model.parking_cells:
                continue
            for agent in list(cell.agents):
                if isinstance(agent, Car) and not isinstance(agent, Ambulance):
                    agent.request_priority(self)

    def request_assistance(self, pedestrian):
        """Protocol (Figure 3): confirm and go if available, otherwise say so."""
        if self.state not in ("idle", "returning"):
            self.model.send(self, pedestrian, "unavailable")
            return False

        # Stop on a road cell next to the pedestrian, the one with the shortest route
        best = None
        for offset in MOVES:
            stop = pedestrian.cell.connections.get(offset)
            if stop not in self.model.service_area:
                continue  # also skips cells it could not drive back from
            path = [] if stop is self.cell else self.model.route_a_star(self.cell, stop)
            if path is not None and (best is None or len(path) < len(best[1])):
                best = (stop, path)
        if best is None:
            self.model.send(self, pedestrian, "unavailable")
            return False

        self.patient = pedestrian
        self.model.send(self, pedestrian, "assistance confirmed")
        self.go_to(best[0], "dispatched", best[1])
        return True

    def go_to(self, goal, state, path=None):
        self.destination = goal
        self.path = path if path is not None else (self.model.route_a_star(self.cell, goal) or [])
        self.state = state
        self.arrived = False
        self.waiting = 0
        if not self.path:
            self.on_arrival()

    def on_arrival(self):
        if self.state == "dispatched":
            self.model.send(self, self.patient, "arrived")
            self.patient.assistance_arrived()
            self.state = "assisting"
            self.assist_left = self.assist_time
        else:
            self.state = "idle"
            self.arrived = True


class Motorcycle(Car):
    def __init__(self, model, cell, destination, patience=2):
        super().__init__(model, cell, destination, patience)
        self.splitting_steps = 0

    @property
    def splitting(self):
        return self.model.is_road(self.cell) and any(
            isinstance(a, Car) and a is not self for a in self.cell.agents
        )

    def step(self):
        super().step()
        if not self.arrived and self.splitting:
            self.splitting_steps += 1

MOVES = ((0, 1), (0, -1), (1, 0), (-1, 0))