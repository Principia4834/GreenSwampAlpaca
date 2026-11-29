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

// gsShutdown.js
// Browser-side shutdown: closes child windows (charts, telescope views), tells other
// tabs/windows of this app to close or show the stopping page, then posts to /shutdown,
// whose response is a static page with no Blazor/SignalR.

window.gsShutdown = (() => {
    const channel = 'BroadcastChannel' in window ? new BroadcastChannel('gs-shutdown') : null;

    // Script-opened windows can close themselves; other tabs show the stopping page instead.
    if (channel) {
        channel.onmessage = () => {
            window.close();
            setTimeout(() => location.replace('/stopped'), 200);
        };
    }

    return {
        begin: () => {
            Object.values(window.gsChartWindows || {}).forEach(w => {
                try { w.close(); } catch { /* already closed */ }
            });
            window.gsChartWindows = {};

            if (channel) channel.postMessage('stop');

            const form = document.createElement('form');
            form.method = 'POST';
            form.action = '/shutdown';
            document.body.appendChild(form);
            form.submit();
        }
    };
})();
