// Flowchemy's workflow canvas (DEC-004). Blazor renders the cards, the ports and one <g> per link; this module owns
// everything that follows the pointer, so a drag never re-renders Blazor: panning and zooming the world, moving a card
// until it is dropped, the line that follows the pointer while linking, and the link curves, which depend on where the
// cards' ports are laid out. It reports only finished gestures to .NET.

const minZoom = 0.25;
const maxZoom = 2;

/**
 * Attaches the canvas behaviour to a canvas element.
 * @param {HTMLElement} root The canvas element; it contains `.world` with the cards and `svg.links`.
 * @param {any} dotnet The .NET object that receives NodeMoved, ViewportChanged, LinkDropped, BackgroundClicked and
 *     DeletePressed.
 * @param {{ x: number, y: number, zoom: number, grid: number, locked: boolean, compatible: Record<string, string[]> }} options
 * @returns {object} The controller .NET calls back.
 */
export function attach(root, dotnet, options) {
    const world = root.querySelector(".world");
    const svg = root.querySelector("svg.links");
    let view = { x: options.x, y: options.y, zoom: options.zoom };
    let locked = !!options.locked;
    const grid = options.grid || 24;
    const compatible = options.compatible || {};
    let gesture = null;
    let notifyTimer = 0;
    let frame = 0;

    const apply = () => {
        world.style.transform = `translate(${view.x}px, ${view.y}px) scale(${view.zoom})`;
        const size = grid * view.zoom;
        root.style.backgroundSize = `${size}px ${size}px`;
        root.style.backgroundPosition = `${view.x}px ${view.y}px`;
    };

    const notifyViewport = () => {
        clearTimeout(notifyTimer);
        notifyTimer = setTimeout(() => dotnet.invokeMethodAsync("ViewportChanged", view.x, view.y, view.zoom), 250);
    };

    // A point in the page, in canvas (world) coordinates.
    const toWorld = (clientX, clientY) => {
        const box = root.getBoundingClientRect();
        return { x: (clientX - box.left - view.x) / view.zoom, y: (clientY - box.top - view.y) / view.zoom };
    };

    // The centre of a port handle, in world coordinates.
    const centreOf = element => {
        const box = element.getBoundingClientRect();
        return toWorld(box.left + box.width / 2, box.top + box.height / 2);
    };

    const curve = (from, to) => {
        const bend = Math.max(40, Math.abs(to.x - from.x) / 2);
        return `M ${from.x} ${from.y} C ${from.x + bend} ${from.y}, ${to.x - bend} ${to.y}, ${to.x} ${to.y}`;
    };

    const outPort = (node, port) => root.querySelector(`[data-node="${CSS.escape(node)}"] [data-port-out="${CSS.escape(port)}"]`);

    const inPort = (node, port, name) => {
        const card = `[data-node="${CSS.escape(node)}"]`;
        const handle = `[data-port-in="${CSS.escape(port)}"]`;
        return (name && root.querySelector(`${card} ${handle}[data-port-name="${CSS.escape(name)}"]`))
            || root.querySelector(`${card} ${handle}:not([data-port-name])`);
    };

    // Draws one link from its ports' places; links whose ports aren't rendered are hidden.
    const draw = group => {
        const [fromNode, fromPort] = split(group.dataset.from);
        const [toNode, toPort] = split(group.dataset.to);
        const start = outPort(fromNode, fromPort);
        const end = inPort(toNode, toPort, group.dataset.name);
        if (!start || !end) {
            group.style.display = "none";
            return;
        }

        group.style.display = "";
        const d = curve(centreOf(start), centreOf(end));
        for (const path of group.querySelectorAll("path")) {
            path.setAttribute("d", d);
        }

        const button = root.querySelector(`[data-link-delete="${CSS.escape(group.dataset.link)}"]`);
        if (button) {
            const path = group.querySelector("path");
            const middle = path.getPointAtLength(path.getTotalLength() / 2);
            button.style.left = `${middle.x}px`;
            button.style.top = `${middle.y}px`;
        }
    };

    const refresh = () => {
        cancelAnimationFrame(frame);
        frame = 0;
        for (const group of svg.querySelectorAll("g[data-link]")) {
            draw(group);
        }
    };

    const refreshSoon = () => {
        if (!frame) {
            frame = requestAnimationFrame(refresh);
        }
    };

    // The links of a card with their ends' positions now, and which ends move with the card.
    const endsOf = node => [...svg.querySelectorAll("g[data-link]")]
        .filter(group => split(group.dataset.from)[0] === node || split(group.dataset.to)[0] === node)
        .map(group => {
            const [fromNode, fromPort] = split(group.dataset.from);
            const [toNode, toPort] = split(group.dataset.to);
            const start = outPort(fromNode, fromPort);
            const end = inPort(toNode, toPort, group.dataset.name);
            return start && end
                ? { group, paths: [...group.querySelectorAll("path")], from: centreOf(start), to: centreOf(end), movesFrom: fromNode === node, movesTo: toNode === node }
                : null;
        })
        .filter(end => end);

    const moveCard = move => {
        move.card.style.transform = `translate(${move.dx}px, ${move.dy}px)`;
        for (const end of move.links) {
            const from = end.movesFrom ? { x: end.from.x + move.dx, y: end.from.y + move.dy } : end.from;
            const to = end.movesTo ? { x: end.to.x + move.dx, y: end.to.y + move.dy } : end.to;
            const d = curve(from, to);
            for (const path of end.paths) {
                path.setAttribute("d", d);
            }
        }
    };

    // The input port under the pointer, or the nearest one within reach, so a drop needn't hit the small dot exactly;
    // a drop on a port's row counts as a drop on its port.
    const nearestInPort = (clientX, clientY) => {
        const under = document.elementFromPoint(clientX, clientY);
        const direct = under?.closest("[data-port-in]")
            || under?.closest(".port-row, .entry")?.querySelector("[data-port-in]");
        if (direct) {
            return direct;
        }

        let best = null;
        let bestDistance = 28;
        for (const handle of root.querySelectorAll("[data-port-in]")) {
            const box = handle.getBoundingClientRect();
            const distance = Math.hypot(box.left + box.width / 2 - clientX, box.top + box.height / 2 - clientY);
            if (distance < bestDistance) {
                best = handle;
                bestDistance = distance;
            }
        }

        return best;
    };

    const markTargets = dataType => {
        const accepted = compatible[dataType] || [dataType];
        for (const handle of root.querySelectorAll("[data-port-in]")) {
            handle.classList.add(accepted.includes(handle.dataset.type) ? "compatible" : "incompatible");
        }
    };

    const clearTargets = () => {
        for (const handle of root.querySelectorAll(".compatible, .incompatible")) {
            handle.classList.remove("compatible", "incompatible");
        }
    };

    const onPointerDown = event => {
        if (event.button !== 0) {
            return;
        }

        const portOut = event.target.closest("[data-port-out]");
        const handle = event.target.closest("[data-drag-handle]");
        const card = event.target.closest("[data-node]");
        if (portOut) {
            const node = portOut.closest("[data-node]").dataset.node;
            const preview = document.createElementNS("http://www.w3.org/2000/svg", "path");
            preview.classList.add("link-preview");
            svg.appendChild(preview);
            gesture = { kind: "link", node, port: portOut.dataset.portOut, start: centreOf(portOut), preview };
            markTargets(portOut.dataset.type);
        } else if (handle && card && !locked && !event.target.closest("input, textarea, button, [role='button']")) {
            gesture = {
                kind: "move",
                card,
                node: card.dataset.node,
                left: parseFloat(card.style.left) || 0,
                top: parseFloat(card.style.top) || 0,
                startX: event.clientX,
                startY: event.clientY,
                links: endsOf(card.dataset.node),
                dx: 0,
                dy: 0,
                frame: 0,
                moved: false,
            };
        } else if (!card && !event.target.closest("[data-link], [data-link-delete], .canvas-overlay")) {
            gesture = { kind: "pan", startX: event.clientX, startY: event.clientY, x: view.x, y: view.y, moved: false };
            root.classList.add("panning");
        } else {
            return;
        }

        // preventDefault keeps the browser from selecting text, which also keeps the focus where it was: move it to
        // the canvas, so a field being edited commits its value and Delete reaches the canvas.
        root.setPointerCapture(event.pointerId);
        event.preventDefault();
        root.focus({ preventScroll: true });
    };

    const onPointerMove = event => {
        if (!gesture) {
            return;
        }

        if (gesture.kind === "pan") {
            view.x = gesture.x + event.clientX - gesture.startX;
            view.y = gesture.y + event.clientY - gesture.startY;
            gesture.moved = true;
            apply();
        } else if (gesture.kind === "move") {
            // A transform moves the card without a new layout, and the links' ends are offsets of positions read once
            // at the start, so a move reads nothing from the page; at most one update is drawn per frame.
            gesture.dx = (event.clientX - gesture.startX) / view.zoom;
            gesture.dy = (event.clientY - gesture.startY) / view.zoom;
            gesture.moved = true;
            const move = gesture;
            move.frame ||= requestAnimationFrame(() => {
                move.frame = 0;
                moveCard(move);
            });
        } else {
            gesture.preview.setAttribute("d", curve(gesture.start, toWorld(event.clientX, event.clientY)));
        }
    };

    const onPointerUp = event => {
        if (!gesture) {
            return;
        }

        const done = gesture;
        gesture = null;
        root.classList.remove("panning");
        if (root.hasPointerCapture(event.pointerId)) {
            root.releasePointerCapture(event.pointerId);
        }

        if (done.kind === "pan") {
            if (done.moved) {
                notifyViewport();
            } else {
                dotnet.invokeMethodAsync("BackgroundClicked");
            }
        } else if (done.kind === "move") {
            cancelAnimationFrame(done.frame);
            if (!done.moved) {
                return;
            }

            const left = Math.round((done.left + done.dx) / grid) * grid;
            const top = Math.round((done.top + done.dy) / grid) * grid;
            done.card.style.transform = "";
            done.card.style.left = `${left}px`;
            done.card.style.top = `${top}px`;
            for (const end of done.links) {
                draw(end.group);
            }

            dotnet.invokeMethodAsync("NodeMoved", done.node, left, top);
        } else {
            done.preview.remove();
            clearTargets();
            const target = nearestInPort(event.clientX, event.clientY);
            const targetNode = target?.closest("[data-node]")?.dataset.node;
            if (target && targetNode) {
                dotnet.invokeMethodAsync("LinkDropped", done.node, done.port, targetNode, target.dataset.portIn, target.dataset.portName || null);
            }
        }
    };

    const onWheel = event => {
        if (event.target.closest("textarea, .canvas-overlay, .mud-popover")) {
            return;
        }

        event.preventDefault();
        const box = root.getBoundingClientRect();
        zoomAt(event.clientX - box.left, event.clientY - box.top, Math.exp(-event.deltaY * 0.0015));
    };

    // Delete removes the selection, except while typing in a field of a card.
    const onKeyDown = event => {
        if ((event.key === "Delete" || event.key === "Backspace")
            && !event.target.closest("input, textarea, select, [contenteditable='true'], .mud-popover")) {
            event.preventDefault();
            dotnet.invokeMethodAsync("DeletePressed");
        }
    };

    const zoomAt = (px, py, factor) => {
        const zoom = Math.min(maxZoom, Math.max(minZoom, view.zoom * factor));
        view.x = px - (px - view.x) * (zoom / view.zoom);
        view.y = py - (py - view.y) * (zoom / view.zoom);
        view.zoom = zoom;
        apply();
        notifyViewport();
    };

    root.addEventListener("pointerdown", onPointerDown);
    root.addEventListener("pointermove", onPointerMove);
    root.addEventListener("pointerup", onPointerUp);
    root.addEventListener("pointercancel", onPointerUp);
    root.addEventListener("wheel", onWheel, { passive: false });
    root.addEventListener("keydown", onKeyDown);
    const resized = new ResizeObserver(refreshSoon);
    resized.observe(world);
    const observeCards = () => {
        for (const card of world.querySelectorAll("[data-node]")) {
            resized.observe(card);
        }
    };

    apply();

    return {
        /** Redraws every link, observing new cards; .NET calls it after each render. */
        refresh: () => {
            observeCards();
            refresh();
        },
        /** Zooms by a factor around the middle of the canvas. */
        zoomBy: factor => zoomAt(root.clientWidth / 2, root.clientHeight / 2, factor),
        /** Fits every card into view, with a margin, at most at 100%. */
        fit: () => {
            const cards = [...world.querySelectorAll("[data-node]")];
            if (cards.length === 0) {
                view = { x: 0, y: 0, zoom: 1 };
            } else {
                const left = Math.min(...cards.map(card => card.offsetLeft));
                const top = Math.min(...cards.map(card => card.offsetTop));
                const right = Math.max(...cards.map(card => card.offsetLeft + card.offsetWidth));
                const bottom = Math.max(...cards.map(card => card.offsetTop + card.offsetHeight));
                const margin = 48;
                const zoom = Math.min(1, Math.max(minZoom,
                    Math.min((root.clientWidth - 2 * margin) / (right - left), (root.clientHeight - 2 * margin) / (bottom - top))));
                view = {
                    x: (root.clientWidth - (right - left) * zoom) / 2 - left * zoom,
                    y: (root.clientHeight - (bottom - top) * zoom) / 2 - top * zoom,
                    zoom,
                };
            }

            apply();
            notifyViewport();
        },
        /** The centre of the visible canvas, in world coordinates, where a clicked widget goes. */
        centre: () => toWorld(root.getBoundingClientRect().left + root.clientWidth / 2, root.getBoundingClientRect().top + root.clientHeight / 2),
        /** A point in the page in world coordinates, for a widget dropped from the panel. */
        toWorld: (clientX, clientY) => toWorld(clientX, clientY),
        /** Stops or allows moving cards; panning and zooming still work. */
        setLocked: value => {
            locked = !!value;
        },
        /** Detaches every listener. */
        dispose: () => {
            clearTimeout(notifyTimer);
            cancelAnimationFrame(frame);
            resized.disconnect();
            root.removeEventListener("pointerdown", onPointerDown);
            root.removeEventListener("pointermove", onPointerMove);
            root.removeEventListener("pointerup", onPointerUp);
            root.removeEventListener("pointercancel", onPointerUp);
            root.removeEventListener("wheel", onWheel);
            root.removeEventListener("keydown", onKeyDown);
        },
    };
}

function split(address) {
    const dot = address.indexOf(".");
    return [address.slice(0, dot), address.slice(dot + 1)];
}
