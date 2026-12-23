// How Code Rain decides whether to install a new version, in C++.
#include <compare>
#include <filesystem>
#include <fstream>
#include <iterator>
#include <sstream>
#include <string>

struct Version {
    int major = 0, minor = 0, patch = 0;
    auto operator<=>(const Version&) const = default;
    static Version parse(std::string tag) {
        if (!tag.empty() && tag.front() == 'v') tag.erase(0, 1);
        Version v;
        char point;
        std::istringstream(tag) >> v.major >> point >> v.minor >> point >> v.patch;
        return v;
    }
};

struct Release { std::string tag, digest; };

bool wanted(const Release& found, const Version& current) { return Version::parse(found.tag) > current; }

void install(const std::filesystem::path& download, const std::filesystem::path& program) {
    const auto waiting = std::filesystem::path(program).concat(".tmp");
    std::filesystem::copy_file(download, waiting, std::filesystem::copy_options::overwrite_existing);
    std::filesystem::rename(waiting, program);
}
