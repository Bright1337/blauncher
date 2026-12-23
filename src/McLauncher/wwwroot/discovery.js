const observers = new WeakMap();

export function observe(sentinel, dotNetReference) {
    observers.get(sentinel)?.disconnect();

    const observer = new IntersectionObserver(entries => {
        if (!entries.some(entry => entry.isIntersecting)) return;

        observer.unobserve(sentinel);
        void dotNetReference.invokeMethodAsync("LoadMoreFromScrollAsync").catch(() => {});
    }, {
        root: document.querySelector("main"),
        rootMargin: "0px 0px 600px 0px"
    });

    observers.set(sentinel, observer);
    observer.observe(sentinel);
}

export function dispose(sentinel) {
    observers.get(sentinel)?.disconnect();
    observers.delete(sentinel);
}