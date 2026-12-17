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

// Speak text using the Web Speech API.
// voiceName: exact voice name string, or "" to use the browser default.
// volumePct: integer 0-100; converted to 0.0-1.0 for the API.
// rate:      speech rate (0.1-10, default 0.8).

// Returns a Promise that resolves to the voices list, waiting for the browser
// to finish loading them if they are not yet available.
function getVoicesAsync() {
    return new Promise(resolve => {
        const voices = window.speechSynthesis.getVoices();
        if (voices.length > 0) {
            resolve(voices);
        } else {
            window.speechSynthesis.addEventListener(
                'voiceschanged',
                () => resolve(window.speechSynthesis.getVoices()),
                { once: true }
            );
        }
    });
}

export async function speak(text, voiceName = "", volumePct = 100, rate = 0.8) {
    if (!window.speechSynthesis) return;

    // Resume audio context if it's suspended (required for speech synthesis to work
    // when the tab is not focused or has navigated away from the page).
    try {
        if (window.AudioContext && typeof window.AudioContext === 'function') {
            const audioContext = new (window.AudioContext || window.webkitAudioContext)();
            if (audioContext.state === 'suspended') {
                await audioContext.resume();
            }
        }
    } catch (e) {
        // AudioContext might not be available in all browsers; continue anyway.
    }

    window.speechSynthesis.cancel();
    const utterance = new SpeechSynthesisUtterance(text);
    utterance.rate = rate;
    utterance.volume = Math.max(0, Math.min(100, volumePct)) / 100;
    if (voiceName) {
        const voices = await getVoicesAsync();
        const match = voices.find(v => v.name === voiceName);
        if (match) utterance.voice = match;
    }
    window.speechSynthesis.speak(utterance);
}

export function stop() {
    if (window.speechSynthesis) window.speechSynthesis.cancel();
}

// Returns a JSON array of available voice objects filtered by the given BCP-47 language tag.
// Pass "" to return all voices.
export async function getVoices(languageTag = "") {
    if (!window.speechSynthesis) return "[]";
    const voices = await getVoicesAsync();
    const filtered = languageTag
        ? voices.filter(v => v.lang.toLowerCase().startsWith(languageTag.toLowerCase()))
        : voices;
    return JSON.stringify(filtered.map(v => ({ name: v.name, lang: v.lang, default: v.default })));
}

// Returns the browser's preferred BCP-47 language tag (e.g. "en-US").
export function getLanguage() {
    return window.navigator?.language ?? "";
}