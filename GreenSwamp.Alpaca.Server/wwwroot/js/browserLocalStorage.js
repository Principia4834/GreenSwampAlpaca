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

function operationResult(operation) {
    try {
        operation();
        return { available: true, error: null };
    } catch (error) {
        return { available: false, error: error?.name || 'StorageError' };
    }
}

export function getItem(key) {
    try {
        return { available: true, value: window.localStorage.getItem(key), error: null };
    } catch (error) {
        return { available: false, value: null, error: error?.name || 'StorageError' };
    }
}

export function setItem(key, value) {
    return operationResult(() => window.localStorage.setItem(key, value));
}

export function removeItem(key) {
    return operationResult(() => window.localStorage.removeItem(key));
}