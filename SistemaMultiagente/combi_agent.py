from agents import Car, Pedestrian


class Combi(Car):
    """Public transport: drives around a loop of bus stops, picking up and dropping off passengers."""

    pothole_immune = True

    def __init__(self, model, route, line=None, capacity = 12, stop_time = 3, patience = 3):
        """route: bus stop numbers in the order of the combi visits them, e.g. [1, 2, 3, 4]."""
        start = model.bus_stops[route[0]]
        first_destination = model.bus_stops[route[1]]
        super().__init__(model, start, first_destination, patience)

        self.route = route
        self.line = line            # name of the combi line, e.g. "Oriente"
        self.next_stop = 1          # position in route of the stop we're driving to
        self.capacity = capacity    # max passengers
        self.riders = []
        self.stop_time = stop_time  # steps it stays at each stop
        self.stop_timer = 0         # steps left at the current stop (0 = driving)

        # Metrics (Revision 1: time the combis stay stopped)
        self.steps_stopped = 0
        self.transported = 0

    def step(self):
        """At a stop: wait while passengers get on and off. Otherwise drive like a car."""
        if self.stop_timer > 0:
            self.stop_timer -= 1
            self.steps_stopped += 1
            if self.stop_timer == 0:
                self.drive_to_next_stop()
        else:
            super().step()
        for rider in self.riders:   # passengers travel inside the combi
            rider.cell = self.cell

    def on_arrival(self):
        """Called by Car.step() when the combi reaches the stop it was driving to."""
        stop = self.route[self.next_stop]
        # Proposed scenario: only stop if someone gets off here or asked to get on
        if self.model.communication and not self.has_business_at(stop):
            self.drive_to_next_stop()
            return
        self.exchange_passengers(stop)
        self.stop_timer = self.stop_time

    def has_business_at(self, stop):
        """Does someone get off here, or is someone waiting here for this combi (with room)?"""
        if any(rider.alight_stop == stop for rider in self.riders):
            return True
        free_seats = self.capacity - len(self.riders)
        return (self.model.combi_service and free_seats > 0
                and any(self.serves(p) for p in self.model.waiting_at[stop]))

    def serves(self, passenger):
        """Does this combi go from the passenger's stop to the stop where they get off?"""
        return passenger.board_stop in self.route and passenger.alight_stop in self.route

    def exchange_passengers(self, stop):
        """Riders for this stop get off; waiting pedestrians get on while there is room."""
        for rider in [r for r in self.riders if r.alight_stop == stop]:
            self.riders.remove(rider)
            self.transported += 1
            self.model.send(self, rider, "your stop")
            rider.get_off()
        if not self.model.combi_service:
            return
        for passenger in list(self.model.waiting_at[stop]):
            if not self.serves(passenger):
                continue
            if len(self.riders) >= self.capacity:
                self.model.send(self, passenger, "full")
                continue
            self.model.send(self, passenger, "boarding confirmed")
            self.model.waiting_at[stop].remove(passenger)
            self.riders.append(passenger)
            passenger.get_on(self)

    def drive_to_next_stop(self):
        """Pick the next stop of the route (back to the first after the last) and plan the way."""
        self.next_stop = (self.next_stop + 1) % len(self.route)
        self.destination = self.model.bus_stops[self.route[self.next_stop]]
        self.path = self.model.route_a_star(self.cell, self.destination) or []
        self.waiting = 0

class CombiPassenger(Pedestrian):
    """A pedestrian that takes a combi when it saves enough walking; otherwise just walks.

    Extra states: "waiting_combi" at the stop, "riding" inside a combi.
    """

    def __init__(self, model, cell, destination, patience=10, max_wait=120):
        super().__init__(model, cell, destination, patience)
        self.final_destination = destination
        self.board_stop = None      # stop where it gets on (None = walks the whole way)
        self.alight_stop = None     # stop where it gets off
        self.max_wait = max_wait    # steps to wait at the stop before walking instead
        self.waited = 0
        self.legs = []              # next (board, alight) rides, when it changes line
        self.plan_trip()

    def plan_trip(self):
        """Take the combi (changing line at most once) if it cuts the walk
        to under half.
        """
        if self.arrived or not self.model.combi_service:
            return
        direct = len(self.path)
        to_stop, from_stop = {}, {}     # stop -> walking path (None = can't walk there)
        for stop, sidewalk in self.model.stop_sidewalks.items():
            to_stop[stop] = self.model.walk_route(self.cell, sidewalk)
            from_stop[stop] = self.model.walk_route(sidewalk, self.final_destination)
        best = None
        for legs, between in self.model.combi_trips:
            board, alight = legs[0][0], legs[-1][1]
            if to_stop[board] is None or from_stop[alight] is None:
                continue
            walking = len(to_stop[board]) + between + len(from_stop[alight])
            if walking < direct / 2 and (best is None or walking < best[0]):
                best = (walking, legs)
        if best is not None:
            self.legs = list(best[1])
            self.board_stop, self.alight_stop = self.legs.pop(0)
            self.path = to_stop[self.board_stop]
            self.destination = self.model.stop_sidewalks[self.board_stop]

    def step(self):
        if self.state == "riding":
            return                  # the combi moves us
        if self.state == "waiting_combi":
            self.waited += 1
            if self.waited > self.max_wait or not self.model.combi_service:
                self.give_up_waiting()
            return
        if self.path or self.arrived:
            super().step()
        else:
            self.arrived = True     # already where it was walking to (it starts at its stop)
        # Reached the stop, not the destination yet. Not after an emergency: then it is done.
        if (self.arrived and self.state != "attended" and self.board_stop is not None
                and self.destination is not self.final_destination):
            self.wait_for_combi()

    def wait_for_combi(self):
        """At the stop: wait and tell the combis."""
        self.arrived = False
        self.state = "waiting_combi"
        self.waited = 0
        self.request_ride()

    def request_ride(self):
        """Protocol: tell the combis on the route that we want to get on at this stop."""
        self.model.waiting_at[self.board_stop].append(self)
        for combi in self.model.combis:
            if combi.serves(self):
                self.model.send(self, combi, f"request ride {self.board_stop}->{self.alight_stop}")

    def get_on(self, combi):
        self.state = "riding"
        self.cell = combi.cell

    def get_off(self):
        self.cell = self.model.stop_sidewalks[self.alight_stop]
        if self.legs:           # change line: go to the stop of the next combi
            self.board_stop, self.alight_stop = self.legs.pop(0)
            self.model.transfers += 1
            self.walk_to(self.model.stop_sidewalks[self.board_stop])
            if self.arrived:    # the next combi stops right here
                self.wait_for_combi()
        else:
            self.walk_to(self.final_destination)   

    def give_up_waiting(self):
        self.model.waiting_at[self.board_stop].remove(self)
        self.walk_to(self.final_destination)

    def walk_to(self, goal):
        self.destination = goal
        self.path = self.model.walk_route(self.cell, goal) or []
        self.arrived = not self.path
        self.state = "arrived" if self.arrived else "walking"