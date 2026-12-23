// How Code Rain reads code and gives every word its colour, in C++.
#include <cctype>
#include <string>
#include <string_view>
#include <unordered_set>
#include <vector>

enum class Kind { Keyword, Type, Function, Text, Number, Name, Symbol };
struct Word { std::string text; Kind kind; };

std::vector<Word> read(std::string_view line) {
    static const std::unordered_set<std::string_view> keywords = {"auto", "const", "class", "for", "if", "return", "static", "struct", "template", "while"};
    std::vector<Word> words;
    const auto letter = [](char c) { return std::isalnum(static_cast<unsigned char>(c)) || c == '_'; };
    for (size_t at = 0; at < line.size();) {
        const size_t start = at;
        const char first = line[at++];
        Kind kind = Kind::Symbol;
        if (std::isspace(static_cast<unsigned char>(first))) continue;
        if (first == '"') {
            while (at < line.size() && line[at] != '"') at += line[at] == '\\' ? 2 : 1;
            at = std::min(at + 1, line.size());
            kind = Kind::Text;
        } else if (letter(first)) {
            while (at < line.size() && letter(line[at])) ++at;
            const auto word = line.substr(start, at - start);
            kind = std::isdigit(static_cast<unsigned char>(first)) ? Kind::Number
                 : keywords.contains(word)                         ? Kind::Keyword
                 : at < line.size() && line[at] == '('             ? Kind::Function
                 : std::isupper(static_cast<unsigned char>(first)) ? Kind::Type
                                                                   : Kind::Name;
        }
        words.push_back({std::string(line.substr(start, at - start)), kind});
    }
    return words;
}
