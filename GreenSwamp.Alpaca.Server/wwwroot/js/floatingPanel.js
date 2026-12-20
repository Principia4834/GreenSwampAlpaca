/* Copyright(C) 2025-2026 Andy Watson (andrew.w.watson@btinternet.com)

   This program is free software: you can redistribute it and/or modify
   it under the terms of the GNU General Public License as published
   by the Free Software Foundation, either version 3 of the License, or
   (at your option) any later version.

   This program is distributed in the hope that it will be useful,
   but WITHOUT ANY WARRANTY; without even the implied warranty of
   MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
   GNU General Public License for more details.

   You should have received a copy of the GNU General Public License
   along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/

// Makes an absolutely positioned panel draggable by its handle and keeps it inside its container.
const DEFAULT_OFFSET = 8;
let state = null;

function clamp(value, max) {
    return Math.min(Math.max(value, 0), Math.max(max, 0));
}

function place(x, y) {
    const { panel, container } = state;
    const left = clamp(x, container.clientWidth - panel.offsetWidth);
    const top = clamp(y, container.clientHeight - panel.offsetHeight);
    panel.style.left = `${left}px`;
    panel.style.top = `${top}px`;
    return { left, top };
}

function keepInside() {
    if (!state) return;
    place(state.panel.offsetLeft, state.panel.offsetTop);
}

export function attach(panel, container, dotNetRef, x, y) {
    detach();

    state = { panel, container, dotNetRef, drag: null, observer: null };

    const handle = panel.querySelector('[data-fp-handle]') ?? panel;

    state.onDown = (event) => {
        if (event.button !== 0 || event.target.closest('button, input, label, a')) return;
        state.drag = {
            id: event.pointerId,
            dx: event.clientX - panel.offsetLeft - container.getBoundingClientRect().left,
            dy: event.clientY - panel.offsetTop - container.getBoundingClientRect().top
        };
        handle.setPointerCapture(event.pointerId);
        event.preventDefault();
        event.stopPropagation();
    };

    state.onMove = (event) => {
        if (!state.drag || event.pointerId !== state.drag.id) return;
        const rect = container.getBoundingClientRect();
        place(event.clientX - rect.left - state.drag.dx, event.clientY - rect.top - state.drag.dy);
    };

    state.onUp = (event) => {
        if (!state.drag || event.pointerId !== state.drag.id) return;
        state.drag = null;
        handle.releasePointerCapture(event.pointerId);
        dotNetRef.invokeMethodAsync('OnPanelMoved', panel.offsetLeft, panel.offsetTop);
    };

    state.handle = handle;
    handle.addEventListener('pointerdown', state.onDown);
    handle.addEventListener('pointermove', state.onMove);
    handle.addEventListener('pointerup', state.onUp);
    handle.addEventListener('pointercancel', state.onUp);

    state.observer = new ResizeObserver(keepInside);
    state.observer.observe(container);
    state.observer.observe(panel);

    place(x ?? DEFAULT_OFFSET, y ?? DEFAULT_OFFSET);
}

export function reset() {
    if (state) place(DEFAULT_OFFSET, DEFAULT_OFFSET);
}

export function detach() {
    if (!state) return;
    state.observer?.disconnect();
    state.handle.removeEventListener('pointerdown', state.onDown);
    state.handle.removeEventListener('pointermove', state.onMove);
    state.handle.removeEventListener('pointerup', state.onUp);
    state.handle.removeEventListener('pointercancel', state.onUp);
    state = null;
}
