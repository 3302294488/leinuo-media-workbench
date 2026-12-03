(() => {
    // Each frame, including cross-origin embeds, receives the same early input policy.
    const topic = "leinuo-grid-input/v1";
    const topFrame = window === window.top;
    const host = topFrame && window.chrome && window.chrome.webview;
    const options = { capture: true, passive: false };
    const sheet = new CSSStyleSheet();
    sheet.replaceSync(`
        :root, body { overflow: hidden !important; overscroll-behavior: none !important; }
        * { scrollbar-width: none !important; touch-action: none !important; }
        ::-webkit-scrollbar { display: none !important; }
    `);
    let locked, firstTouch = null;
    let scheduled = false;
    function measure() {
        if (!locked || !host || scheduled) return;
        scheduled = true;
        requestAnimationFrame(() => {
            scheduled = false;
            if (!locked || !document.body) return;
            const width = Math.max(document.documentElement.scrollWidth, document.body.scrollWidth);
            if (width > innerWidth + 3 && width <= 1920) host.postMessage("grid-width:" + width);
        });
    }
    if (host) {
        document.addEventListener("DOMContentLoaded", () => {
            const observer = new ResizeObserver(measure);
            observer.observe(document.documentElement);
            if (document.body) observer.observe(document.body);
            measure();
        }, {once:true});
        window.addEventListener("load", measure);
        window.addEventListener("resize", measure);
    }

    function tell(frame, action, value) {
        frame.postMessage({ topic, action, value }, "*");
    }
    function lock(value) {
        if (locked === value) return;
        locked = value;
        firstTouch = null;
        const others = document.adoptedStyleSheets.filter(item => item !== sheet);
        document.adoptedStyleSheets = locked ? [...others, sheet] : others;
        for (let i = 0; i < frames.length; i++) tell(frames[i], "mode", locked);
    }
    function turn(direction) {
        if (!locked) return;
        if (topFrame) {
            if (host) host.postMessage(direction > 0 ? "grid-next" : "grid-previous");
        } else tell(parent, "turn", direction);
    }
    function activate() {
        if (topFrame) { if (host) host.postMessage("account-active"); }
        else tell(parent, "active");
    }
    window.addEventListener("pointerdown", event => { if (event.isTrusted) activate(); }, {capture:true, passive:true});
    function stop(event) {
        event.preventDefault();
        event.stopImmediatePropagation();
    }
    window.addEventListener("message", event => {
        const message = event.data;
        if (!message || message.topic !== topic) return;
        if (!topFrame && event.source === parent && message.action === "mode") {
            if (typeof message.value === "boolean") lock(message.value);
            return;
        }
        for (let i = 0; i < frames.length; i++) {
            if (event.source !== frames[i]) continue;
            if (message.action === "ready") tell(frames[i], "mode", locked);
            if (message.action === "active") activate();
            if (message.action === "turn" && (message.value === 1 || message.value === -1)) turn(message.value);
            break;
        }
    });
    if (host) host.addEventListener("message", event => {
        if (event.data === "grid-lock" || event.data === "grid-unlock") {
            lock(event.data === "grid-lock");
            measure();
        }
    });
    lock(true);
    if (!topFrame) tell(parent, "ready");

    window.addEventListener("wheel", event => {
        if (!locked || event.ctrlKey) return;
        stop(event);
        if (!event.isTrusted) return;
        const delta = Math.abs(event.deltaX) > Math.abs(event.deltaY) ? event.deltaX : event.deltaY;
        if (delta) turn(Math.sign(delta));
    }, options);
    window.addEventListener("touchstart", event => {
        firstTouch = locked && event.touches.length === 1 ? event.touches[0].clientY : null;
    }, { capture: true, passive: true });
    window.addEventListener("touchmove", event => { if (locked) stop(event); }, options);
    window.addEventListener("touchend", event => {
        if (locked && firstTouch !== null && event.changedTouches.length) {
            const delta = firstTouch - event.changedTouches[0].clientY;
            if (Math.abs(delta) > 50 && event.isTrusted) { stop(event); turn(Math.sign(delta)); }
        }
        firstTouch = null;
    }, options);
    window.addEventListener("touchcancel", () => { firstTouch = null; });
    window.addEventListener("mousedown", event => { if (locked && event.button === 1) stop(event); }, options);
    window.addEventListener("keydown", event => {
        if (!locked || event.altKey || event.metaKey || event.ctrlKey) return;
        const target = event.composedPath()[0];
        if (target && (target.isContentEditable || (target.closest &&
            target.closest("input,textarea,select,button,[role=button],[role=listbox],[role=slider]")))) return;
        if (["ArrowUp","ArrowDown","ArrowLeft","ArrowRight","Home","End","PageUp","PageDown"," "].includes(event.key)) stop(event);
    }, options);
})();
