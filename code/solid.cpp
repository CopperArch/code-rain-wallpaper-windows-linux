// How Code Rain's cubes knock each other away, in C++.
#include <algorithm>
#include <array>
#include <cmath>
#include <optional>
#include <vector>

struct Vec3 {
    float x = 0, y = 0, z = 0;
    Vec3 operator+(Vec3 o) const { return {x + o.x, y + o.y, z + o.z}; }
    Vec3 operator-(Vec3 o) const { return {x - o.x, y - o.y, z - o.z}; }
    Vec3 operator*(float k) const { return {x * k, y * k, z * k}; }
};

constexpr float dot(Vec3 a, Vec3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
constexpr Vec3 cross(Vec3 a, Vec3 b) { return {a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x}; }
Vec3 spin(Vec3 v, Vec3 axis, float angle) {
    float s = std::sin(angle), c = std::cos(angle);
    return v * c + cross(axis, v) * s + axis * (dot(axis, v) * (1 - c));
}

struct Cube {
    Vec3 center, velocity, spinning, axis{0, 1, 0};
    float angle = 0, half = 2.15f;
    std::array<Vec3, 3> sides() const {
        return {spin({1, 0, 0}, axis, angle), spin({0, 1, 0}, axis, angle), spin({0, 0, 1}, axis, angle)};
    }
    float weight() const { return half * half * half; }
    Vec3 speedAt(Vec3 point) const { return velocity + cross(spinning, point - center); }
    float ease(Vec3 point, Vec3 way) const {
        const Vec3 twist = cross(point - center, way);
        return (1 + 1.5f * dot(twist, twist) / (half * half)) / weight();
    }
    void push(Vec3 point, Vec3 blow) {
        velocity = velocity + blow * (1 / weight());
        spinning = spinning + cross(point - center, blow) * (1.5f / (weight() * half * half));
    }
    bool holds(Vec3 point) const {
        for (Vec3 side : sides())
            if (std::abs(dot(point - center, side)) > half) return false;
        return true;
    }
    std::array<Vec3, 8> corners() const {
        std::array<Vec3, 8> all;
        const auto s = sides();
        for (int i = 0; i < 8; ++i)
            all[i] = center + s[0] * (i & 1 ? half : -half) + s[1] * (i & 2 ? half : -half) + s[2] * (i & 4 ? half : -half);
        return all;
    }
};

struct Hit { Vec3 way; float depth; };

std::optional<Hit> touch(const Cube& a, const Cube& b) {
    const Vec3 between = b.center - a.center;
    const auto p = a.sides(), q = b.sides();
    std::vector<Vec3> ways(p.begin(), p.end());
    ways.insert(ways.end(), q.begin(), q.end());
    for (Vec3 u : p)
        for (Vec3 v : q) ways.push_back(cross(u, v));
    Hit best{{}, INFINITY};
    for (Vec3 way : ways) {
        const float length = std::sqrt(dot(way, way));
        if (length < 0.01f) continue;
        way = way * (1 / length);
        float reach = 0;
        for (Vec3 u : p) reach += std::abs(dot(way, u)) * a.half;
        for (Vec3 v : q) reach += std::abs(dot(way, v)) * b.half;
        const float along = dot(between, way), depth = reach - std::abs(along);
        if (depth <= 0) return std::nullopt;
        if (depth < best.depth) best = {along < 0 ? way * -1 : way, depth};
    }
    return best;
}

Vec3 meeting(const Cube& a, const Cube& b) {
    Vec3 sum;
    int count = 0;
    for (Vec3 p : a.corners()) if (b.holds(p)) sum = sum + p, ++count;
    for (Vec3 p : b.corners()) if (a.holds(p)) sum = sum + p, ++count;
    return count ? sum * (1.0f / count) : (a.center + b.center) * 0.5f;
}

void collide(std::vector<Cube>& cubes) {
    for (size_t i = 0; i < cubes.size(); ++i)
        for (size_t j = i + 1; j < cubes.size(); ++j) {
            Cube &a = cubes[i], &b = cubes[j];
            const auto hit = touch(a, b);
            if (!hit) continue;
            const Vec3 point = meeting(a, b);
            const float closing = dot(a.speedAt(point) - b.speedAt(point), hit->way);
            if (closing > 0) {
                const float blow = 1.95f * closing / (a.ease(point, hit->way) + b.ease(point, hit->way));
                a.push(point, hit->way * -blow);
                b.push(point, hit->way * blow);
            }
            const float share = b.weight() / (a.weight() + b.weight());
            a.center = a.center - hit->way * (hit->depth * share);
            b.center = b.center + hit->way * (hit->depth * (1 - share));
        }
}
