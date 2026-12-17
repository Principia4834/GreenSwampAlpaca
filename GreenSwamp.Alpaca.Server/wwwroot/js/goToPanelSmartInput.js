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

window.goToPanelSmartInput = {
    formatAndPreserveCaret: function (elementId, formattedValue, oldValue) {
        const input = document.getElementById(elementId);
        if (!input || typeof formattedValue !== "string") {
            return;
        }

        const selectionStart = input.selectionStart ?? oldValue?.length ?? 0;
        const selectionEnd = input.selectionEnd ?? selectionStart;
        const delta = formattedValue.length - (oldValue || "").length;

        input.value = formattedValue;

        const newStart = Math.max(0, selectionStart + delta);
        const newEnd = Math.max(newStart, selectionEnd + delta);
        input.setSelectionRange(newStart, newEnd);
    }
};
