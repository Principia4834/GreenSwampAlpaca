export function create(dotNet) {
    let running = false;
    let frame = 0;
    let hadPad = false;
    let previousDirection = null;
    let previousButtons = [];

    const actions = [[1, 'stop'], [4, 'slower'], [5, 'faster'], [0, 'tracking'], [2, 'home'], [3, 'park']];

    function call(method, ...args) {
        dotNet.invokeMethodAsync(method, ...args).catch(error => console.error('Gamepad call failed', error));
    }

    function direction(buttons) {
        const vertical = (buttons[12]?.pressed ? 1 : 0) - (buttons[13]?.pressed ? 1 : 0);
        const horizontal = (buttons[15]?.pressed ? 1 : 0) - (buttons[14]?.pressed ? 1 : 0);
        return (vertical > 0 ? 'North' : vertical < 0 ? 'South' : '') +
            (horizontal > 0 ? 'East' : horizontal < 0 ? 'West' : '') || null;
    }

    // Safety stop: abort motion started by the gamepad
    function safetyStop() {
        if (previousDirection !== null) call('OnStopPressed');
        previousDirection = null;
    }

    function poll() {
        if (!running) return;
        const pad = Array.from(navigator.getGamepads()).find(p => p && p.connected && p.mapping === 'standard');
        if (!pad) {
            if (hadPad) safetyStop();
            hadPad = false;
            previousButtons = [];
        } else {
            hadPad = true;
            const next = direction(pad.buttons);
            if (next !== previousDirection) {
                if (previousDirection !== null) call('OnButtonUp', previousDirection);
                if (next !== null) call('OnButtonDown', next);
                previousDirection = next;
            }
            for (const [index, action] of actions) {
                if (pad.buttons[index]?.pressed && !previousButtons[index]) {
                    if (action === 'stop') call('OnStopPressed');
                    else call('GamepadAction', action);
                }
            }
            previousButtons = pad.buttons.map(b => b.pressed);
        }
        frame = requestAnimationFrame(poll);
    }

    function start() {
        if (!navigator.getGamepads) throw new Error('Gamepad API unavailable');
        stop();
        running = true;
        frame = requestAnimationFrame(poll);
    }

    function stop() {
        if (running) safetyStop();
        running = false;
        hadPad = false;
        previousButtons = [];
        cancelAnimationFrame(frame);
    }

    return { start, stop };
}
