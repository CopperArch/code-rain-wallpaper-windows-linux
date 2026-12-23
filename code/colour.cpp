// How Code Rain turns colours round the colour wheel and into light, in C++.
#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>

struct Light { float red, green, blue; };

Light linear(std::uint32_t rgb) {
    const auto part = [&](int shift) { return std::pow(((rgb >> shift) & 255) / 255.0f, 2.2f); };
    return {part(16), part(8), part(0)};
}

std::uint32_t shifted(std::uint32_t rgb, float degrees) {
    const float r = (rgb >> 16 & 255) / 255.0f, g = (rgb >> 8 & 255) / 255.0f, b = (rgb & 255) / 255.0f;
    const float high = std::max({r, g, b}), span = high - std::min({r, g, b});
    if (span == 0) return rgb;
    float hue = high == r ? (g - b) / span : high == g ? 2 + (b - r) / span : 4 + (r - g) / span;
    hue += degrees / 60;
    const auto part = [&](float n) {
        const float k = std::fmod(n + hue + 12, 6.0f);
        return static_cast<std::uint32_t>(std::lround(255 * (high - span * std::clamp(std::min(k, 4 - k), 0.0f, 1.0f))));
    };
    return part(5) << 16 | part(3) << 8 | part(1);
}

constexpr std::array<std::uint32_t, 7> matrixGreen = {0x35FF6B, 0x7DFF9A, 0xB6FF8C, 0x1FE05A, 0x59FF59, 0x2BD964, 0x1E9E48};

float expose(float light, float brightness) { return 1 - std::exp(-light * 1.5f * brightness); }
