export class Emitter {
  #handlers = new Map();
  on(type, fn) {
    const set = this.#handlers.get(type) ?? new Set();
    this.#handlers.set(type, set.add(fn));
    return () => set.delete(fn);
  }
  emit(type, payload) {
    for (const fn of this.#handlers.get(type) ?? []) fn(payload);
  }
}

export const debounce = (fn, wait = 200) => {
  let timer;
  return (...args) => {
    clearTimeout(timer);
    timer = setTimeout(() => fn(...args), wait);
  };
};

export async function retry(task, { tries = 5, base = 100 } = {}) {
  for (let attempt = 0; ; attempt++) {
    try {
      return await task(attempt);
    } catch (error) {
      if (attempt + 1 >= tries) throw error;
      const delay = base * 2 ** attempt * (0.5 + Math.random());
      await new Promise((resolve) => setTimeout(resolve, delay));
    }
  }
}

export async function loadUsers(ids) {
  const load = (id) => retry(() => fetch(`/api/users/${id}`).then((r) => r.json()));
  const users = await Promise.all(ids.map(load));
  return users.filter((u) => u.active).sort((a, b) => a.name.localeCompare(b.name));
}
