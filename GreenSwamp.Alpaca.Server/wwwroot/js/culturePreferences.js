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

const initializationAttemptedKey = "gsAlpacaCultureInitializationAttempted";

export function hasCulturePreference(cookieName) {
    const hasCookie = document.cookie
        .split(";")
        .some(cookie => cookie.trim().startsWith(`${cookieName}=`));

    if (hasCookie) {
        sessionStorage.removeItem(initializationAttemptedKey);
        return true;
    }

    return sessionStorage.getItem(initializationAttemptedKey) === "true";
}

export function getCulturePreference(cookieName) {
    const cookie = document.cookie
        .split(";")
        .map(value => value.trim())
        .find(value => value.startsWith(`${cookieName}=`));

    if (!cookie) {
        return null;
    }

    const value = decodeURIComponent(cookie.slice(cookie.indexOf("=") + 1));
    const match = /^c=([^|]+)\|uic=(.+)$/.exec(value);
    return match ? [match[1], match[2]] : null;
}

export function markInitializationAttempted() {
    sessionStorage.setItem(initializationAttemptedKey, "true");
}