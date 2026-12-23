// How Code Rain's drops fall, in C++.
#include <algorithm>
#include <cmath>
#include <random>
#include <vector>

struct Settings { float angle = 0, speed = 100, amount = 100, length = 100; bool bothWays = false; };
struct Layer { float depth, gain; };
struct Drop { float lane, depth, head, length, gain, fall; int text; bool backwards; };

class Rain {
public:
    Rain(float aspect, int letters, unsigned seed) : aspect(aspect), letters(letters), random(seed) { lay({}); }

    void lay(const Settings& s) {
        const float turn = s.angle * 3.14159265f / 180, across = std::abs(std::cos(turn)), along = std::abs(std::sin(turn));
        const float wide = aspect / fov, tall = 1 / fov, half = across * wide + along * tall;
        run = along * wide + across * tall;
        drops.clear();
        for (const Layer& layer : layers)
            for (float x = -half * layer.depth; x < half * layer.depth; x += cell * 0.95f)
                for (int n = static_cast<int>(0.62f * s.amount / 100 + between(0, 1)); n > 0; --n) {
                    Drop drop{x, layer.depth, 0, 0, layer.gain, 0, 0, s.bothWays && n % 2 == 0};
                    respawn(drop, s);
                    drop.head = between(0, rows(drop));
                    drops.push_back(drop);
                }
    }

    void step(float seconds, const Settings& s) {
        for (Drop& drop : drops) {
            drop.head += drop.fall * seconds * s.speed / 100;
            if (drop.head > rows(drop)) respawn(drop, s);
        }
    }

    size_t size() const { return drops.size(); }

private:
    static constexpr float fov = 2.4142f, cell = 0.36f;
    static constexpr Layer layers[] = {{17, 0.75f}, {23, 0.5f}, {31, 0.32f}};
    float aspect, run = 0;
    int letters;
    std::mt19937 random;
    std::vector<Drop> drops;

    float between(float low, float high) { return std::uniform_real_distribution<float>(low, high)(random); }
    float rows(const Drop& drop) const { return 2 * run * drop.depth / cell + drop.length; }
    void respawn(Drop& drop, const Settings& s) {
        drop.head = -between(0, 25);
        drop.length = std::max(3.0f, between(12, 43) * s.length / 100);
        drop.fall = between(3.5f, 10.5f);
        drop.text = static_cast<int>(random() % letters);
    }
};
