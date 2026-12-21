// Plovoucí okno Diany: přetažení kamkoliv na obrazovce, poloha se pamatuje v prohlížeči.
const KEY = "oh-diana-pos";
const MARGIN = 8;

function clamp(el, left, top) {
    const maxLeft = Math.max(MARGIN, window.innerWidth - el.offsetWidth - MARGIN);
    const maxTop = Math.max(MARGIN, window.innerHeight - el.offsetHeight - MARGIN);
    return [Math.min(Math.max(MARGIN, left), maxLeft), Math.min(Math.max(MARGIN, top), maxTop)];
}

function place(el, left, top) {
    const [l, t] = clamp(el, left, top);
    el.style.left = l + "px";
    el.style.top = t + "px";
    el.style.right = "auto";
    el.style.bottom = "auto";
}

export function init(el) {
    if (!el) return { dispose() { } };

    try {
        const saved = JSON.parse(localStorage.getItem(KEY) || "null");
        if (saved && Number.isFinite(saved.left) && Number.isFinite(saved.top)) place(el, saved.left, saved.top);
    } catch { /* poškozená uložená poloha se ignoruje, platí výchozí vpravo dole */ }

    let drag = null;

    const onDown = e => {
        if (e.button !== undefined && e.button !== 0) return;
        if (e.target.closest("textarea, input, button, a, select")) return;
        const r = el.getBoundingClientRect();
        drag = { dx: e.clientX - r.left, dy: e.clientY - r.top, id: e.pointerId };
        el.setPointerCapture(e.pointerId);
        el.classList.add("diana-dragging");
        e.preventDefault();
    };

    const onMove = e => {
        if (!drag || e.pointerId !== drag.id) return;
        place(el, e.clientX - drag.dx, e.clientY - drag.dy);
    };

    const onUp = e => {
        if (!drag || e.pointerId !== drag.id) return;
        drag = null;
        el.classList.remove("diana-dragging");
        const r = el.getBoundingClientRect();
        try { localStorage.setItem(KEY, JSON.stringify({ left: r.left, top: r.top })); } catch { /* úložiště nemusí být dostupné */ }
    };

    // Po změně velikosti okna nebo okna Diany (sbalení, odpověď) ji udržíme na obrazovce.
    const keepInside = () => {
        if (el.style.left) {
            const r = el.getBoundingClientRect();
            place(el, r.left, r.top);
        }
    };

    el.addEventListener("pointerdown", onDown);
    el.addEventListener("pointermove", onMove);
    el.addEventListener("pointerup", onUp);
    el.addEventListener("pointercancel", onUp);
    window.addEventListener("resize", keepInside);
    const ro = new ResizeObserver(keepInside);
    ro.observe(el);

    return {
        dispose() {
            el.removeEventListener("pointerdown", onDown);
            el.removeEventListener("pointermove", onMove);
            el.removeEventListener("pointerup", onUp);
            el.removeEventListener("pointercancel", onUp);
            window.removeEventListener("resize", keepInside);
            ro.disconnect();
        }
    };
}
