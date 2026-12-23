use std::collections::HashMap;

#[derive(Debug, Clone, PartialEq)]
enum Token { Num(f64), Op(char), Open, Close }

fn lex(src: &str) -> Result<Vec<Token>, String> {
    let mut out = Vec::new();
    let mut it = src.chars().peekable();
    while let Some(&c) = it.peek() {
        match c {
            ' ' => { it.next(); }
            '0'..='9' | '.' => {
                let mut s = String::new();
                while let Some(&d) = it.peek() {
                    if d.is_ascii_digit() || d == '.' { s.push(d); it.next(); } else { break; }
                }
                out.push(Token::Num(s.parse().map_err(|e| format!("{e:?}"))?));
            }
            '+' | '-' | '*' | '/' => { out.push(Token::Op(c)); it.next(); }
            '(' => { out.push(Token::Open); it.next(); }
            ')' => { out.push(Token::Close); it.next(); }
            _ => return Err(format!("unexpected {c}")),
        }
    }
    Ok(out)
}

struct Cache<F: Fn(u64) -> u64> { func: F, seen: HashMap<u64, u64> }

impl<F: Fn(u64) -> u64> Cache<F> {
    fn new(func: F) -> Self { Self { func, seen: HashMap::new() } }
    fn get(&mut self, key: u64) -> u64 {
        if let Some(&v) = self.seen.get(&key) { return v; }
        let v = (self.func)(key);
        self.seen.insert(key, v);
        v
    }
}

fn main() {
    let mut cache = Cache::new(|n| (1..=n).product());
    println!("{} {:?}", cache.get(12), lex("3 * (4 + 5)"));
}
