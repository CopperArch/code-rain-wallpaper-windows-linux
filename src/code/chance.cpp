// How Code Rain leaves its settings to chance, in C++.
#include <functional>
#include <map>
#include <random>
#include <set>
#include <string>

using Look = std::map<std::string, double>;

struct Range { double low, high, step; };

class Chance {
public:
    explicit Chance(unsigned seed) : random(seed) {}

    double pick(const Range& r) {
        const int steps = static_cast<int>((r.high - r.low) / r.step);
        return r.low + r.step * std::uniform_int_distribution<int>(0, steps)(random);
    }

    bool tick(Look& look, const std::set<std::string>& loose, double now, double every) {
        if (loose.empty() || now < due) return false;
        for (const auto& name : loose)
            if (auto found = ranges.find(name); found != ranges.end()) look[name] = pick(found->second);
        due = now + every;
        return true;
    }

private:
    std::mt19937 random;
    double due = 0;
    const std::map<std::string, Range> ranges = {
        {"RainSpeed", {30, 350, 5}},  {"RainAngle", {0, 359, 1}},     {"CubeCount", {1, 6, 1}},
        {"CubeSpin", {30, 400, 10}},  {"ExplodeAfter", {8, 60, 1}},   {"ExplodePower", {50, 400, 10}},
        {"Glow", {50, 250, 5}},       {"ColourCycle", {0, 60, 1}},    {"ViewSpeed", {20, 250, 10}},
    };
};
