"use client";

import { useEffect, useState } from "react";

// The value, but only after it stopped changing for `delay` ms.
// Used for server-side search so typing "maria" sends one request instead of five.
export function useDebouncedValue<T>(value: T, delay = 300) {
  const [debounced, setDebounced] = useState(value);

  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), delay);
    return () => clearTimeout(timer);
  }, [value, delay]);

  return debounced;
}
