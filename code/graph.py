import heapq
from collections import defaultdict

def dijkstra(graph, source):
    dist = defaultdict(lambda: float("inf"))
    dist[source] = 0
    queue = [(0, source)]
    while queue:
        d, node = heapq.heappop(queue)
        if d > dist[node]:
            continue
        for neighbour, weight in graph[node]:
            cost = d + weight
            if cost < dist[neighbour]:
                dist[neighbour] = cost
                heapq.heappush(queue, (cost, neighbour))
    return dict(dist)

class Body:
    def __init__(self, mass, pos, vel):
        self.mass, self.pos, self.vel = mass, pos, vel

    def step(self, bodies, dt, g=6.674e-11):
        for other in bodies:
            if other is self:
                continue
            delta = [b - a for a, b in zip(self.pos, other.pos)]
            r2 = sum(x * x for x in delta) + 1e-9
            pull = g * other.mass / r2 ** 1.5
            self.vel = [v + x * pull * dt for v, x in zip(self.vel, delta)]
        self.pos = [p + v * dt for p, v in zip(self.pos, self.vel)]

def primes(limit):
    sieve = bytearray([1]) * (limit + 1)
    sieve[0:2] = b"\0\0"
    for n in range(2, int(limit ** 0.5) + 1):
        if sieve[n]:
            sieve[n * n::n] = bytes(len(range(n * n, limit + 1, n)))
    return [n for n, ok in enumerate(sieve) if ok]
