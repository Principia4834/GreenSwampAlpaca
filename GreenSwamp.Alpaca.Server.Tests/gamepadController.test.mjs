import test from 'node:test';
import assert from 'node:assert/strict';
import { create } from '../GreenSwamp.Alpaca.Server/wwwroot/js/gamepadController.js';

function harness() {
    const pad = { connected: true, mapping: 'standard', buttons: Array.from({ length: 17 }, () => ({ pressed: false })) };
    let pads = [pad];
    const calls = [];
    let nextFrame;
    Object.defineProperty(globalThis, 'navigator', { configurable: true, value: { getGamepads: () => pads } });
    globalThis.requestAnimationFrame = callback => { nextFrame = callback; return 1; };
    globalThis.cancelAnimationFrame = () => { nextFrame = null; };
    const client = create({ invokeMethodAsync: async (...args) => { calls.push(args); } });
    return {
        pad, calls, client,
        removePad() { pads = []; },
        step() { assert.ok(nextFrame, 'polling is active'); nextFrame(); }
    };
}

test('D-pad changes call the on-screen button handlers', () => {
    const h = harness();
    h.client.start();
    h.pad.buttons[12].pressed = true; h.step();
    h.pad.buttons[15].pressed = true; h.step();
    h.pad.buttons[12].pressed = false; h.step();
    h.pad.buttons[15].pressed = false; h.step();
    assert.deepEqual(h.calls, [
        ['OnButtonDown', 'North'],
        ['OnButtonUp', 'North'], ['OnButtonDown', 'NorthEast'],
        ['OnButtonUp', 'NorthEast'], ['OnButtonDown', 'East'],
        ['OnButtonUp', 'East']
    ]);
    h.client.stop();
});

test('face and shoulder buttons fire once per press', () => {
    const h = harness();
    h.client.start();
    for (const [index, expected] of [[4, ['GamepadAction', 'slower']], [5, ['GamepadAction', 'faster']], [0, ['GamepadAction', 'tracking']],
        [2, ['GamepadAction', 'home']], [3, ['GamepadAction', 'park']], [1, ['OnStopPressed']]]) {
        h.calls.length = 0;
        h.pad.buttons[index].pressed = true; h.step(); h.step();
        h.pad.buttons[index].pressed = false; h.step();
        assert.deepEqual(h.calls, [expected]);
    }
    h.client.stop();
});

test('safety stop when the gamepad disappears or is disabled while moving', () => {
    const h = harness();
    h.client.start();
    h.pad.buttons[12].pressed = true; h.step();
    h.calls.length = 0;
    h.removePad(); h.step();
    assert.deepEqual(h.calls, [['OnStopPressed']]);

    const h2 = harness();
    h2.client.start();
    h2.pad.buttons[13].pressed = true; h2.step();
    h2.calls.length = 0;
    h2.client.stop();
    assert.deepEqual(h2.calls, [['OnStopPressed']]);
});

test('no stop is sent when stopping while idle', () => {
    const h = harness();
    h.client.start(); h.step();
    h.client.stop();
    assert.deepEqual(h.calls, []);
});
