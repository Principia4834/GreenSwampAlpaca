/* Copyright(C) 2019-2026 Rob Morgan (robert.morgan.e@gmail.com)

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

// chartWindowInterop.js
// Opens GS chart pages in separate browser windows and notifies the Blazor
// circuit when a popup is blocked or a child window closes unexpectedly.

window.gsChartWindows = window.gsChartWindows || {};

// The Avalonia desktop client injects invokeCSharpAction; ordinary browsers do not have it.
const gsInDesktopHost = () => typeof window.invokeCSharpAction === 'function';
const gsPostToHost = (message) => window.invokeCSharpAction(JSON.stringify(message));

// Page background as a CSS colour string, so the host window matches it while a child page loads.
const gsPageBackground = () => getComputedStyle(document.body).backgroundColor;

window.chartWindowInterop = {

    // Opens a chart page in a new browser window.
    // dotNetRef: DotNetObjectReference to invoke callbacks on the Blazor component.
    // url:       The Blazor page URL (e.g. "/charts/radec").
    // windowKey: A unique string so we can track and focus-reuse the same window.
    // width, height: Desired window dimensions in pixels.
    open: (dotNetRef, url, windowKey, width, height, measureId, extraHeight) => {
        // If the window for this key is already open, just bring it to the front.
        const existing = window.gsChartWindows[windowKey];
        if (existing && !existing.closed) {
            existing.focus();
            return;
        }

        if (gsInDesktopHost()) {
            // Size the host window from the on-screen panel; the caller's width and height are the fallback.
            const target = measureId && document.getElementById(measureId);
            const rect = target && target.getBoundingClientRect();
            if (rect && rect.width > 0 && rect.height > 0) {
                width = Math.ceil(rect.width) + 16;
                height = Math.ceil(rect.height) + (extraHeight || 0);
            }
            // The host owns the window; this stand-in lets isOpen, close and shutdown work unchanged.
            window.gsChartWindows[windowKey] = {
                closed: false,
                dotNetRef: dotNetRef,
                focus: () => gsPostToHost({ op: 'open', url, key: windowKey, width, height, background: gsPageBackground() }),
                close: () => gsPostToHost({ op: 'close', key: windowKey })
            };
            gsPostToHost({ op: 'open', url, key: windowKey, width, height, background: gsPageBackground() });
            return;
        }

        const features = [
            `width=${width}`,
            `height=${height}`,
            'resizable=yes',
            'scrollbars=yes',
            'toolbar=no',
            'menubar=no',
            'location=no',
            'status=no'
        ].join(',');

        const win = window.open(url, windowKey, features);

        if (!win || win.closed || typeof win.closed === 'undefined') {
            // Popup was blocked — notify the Blazor component to show a snackbar.
            dotNetRef.invokeMethodAsync('OnPopupBlocked', url);
            return;
        }

        window.gsChartWindows[windowKey] = win;

        // Poll until the child window closes and notify the Blazor component.
        const pollInterval = setInterval(() => {
            if (win.closed) {
                clearInterval(pollInterval);
                delete window.gsChartWindows[windowKey];
                dotNetRef.invokeMethodAsync('OnChartWindowClosed', windowKey);
            }
        }, 1000);
    },

    // Closes this (pop-out) window when the window that opened it is closed or gone.
    closeWithOpener: () => {
        if (gsInDesktopHost()) return; // the host closes child windows itself
        if (window.__gsOpenerWatch) return;
        window.__gsOpenerWatch = setInterval(() => {
            if (!window.opener || window.opener.closed) {
                clearInterval(window.__gsOpenerWatch);
                window.close();
            }
        }, 1000);
    },

    // Resizes this (pop-out) window to exactly fit the element with the given id.
    fitToContent: (id) => {
        const el = document.getElementById(id);
        if (!el || window.__gsFitObserver) return;
        let last = '';
        const apply = () => {
            const r = el.getBoundingClientRect();
            const w = Math.ceil(r.right + r.left);
            const h = Math.ceil(r.bottom + 4);
            const key = w + 'x' + h;
            if (key === last) return;
            last = key;
            if (gsInDesktopHost()) {
                gsPostToHost({ op: 'resize', width: w, height: h });
                return;
            }
            const dw = window.outerWidth - window.innerWidth;
            const dh = window.outerHeight - window.innerHeight;
            window.resizeTo(w + dw, h + dh);
        };
        window.__gsFitObserver = new ResizeObserver(apply);
        window.__gsFitObserver.observe(el);
        apply();
    },

    // Called by the desktop host when a child window it owns has been closed.
    onHostClosed: (windowKey) => {
        const entry = window.gsChartWindows[windowKey];
        if (!entry) return;
        entry.closed = true;
        delete window.gsChartWindows[windowKey];
        if (entry.dotNetRef) entry.dotNetRef.invokeMethodAsync('OnChartWindowClosed', windowKey);
    },

    // Returns true if the named window is currently open.
    isOpen: (windowKey) => {
        const win = window.gsChartWindows[windowKey];
        return !!(win && !win.closed);
    },

    // Closes the named window programmatically (e.g. server shutdown).
    close: (windowKey) => {
        const win = window.gsChartWindows[windowKey];
        if (win && !win.closed) win.close();
        delete window.gsChartWindows[windowKey];
    },

    // Triggers a browser download for a data-URI (e.g. PNG from ApexCharts.GetDataUriAsync).
    downloadDataUri: (dataUri, filename) => {
        const link = document.createElement('a');
        link.href = dataUri;
        link.download = filename;
        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);
    },

    // Calls the ApexCharts built-in CSV export on the first chart instance on the page.
    exportChartCsv: (filename) => {
        const instances = window.Apex && window.Apex._chartInstances;
        if (instances && instances.length > 0) {
            instances[0].exports.exportToCSV({ fileName: filename });
        }
    }
};