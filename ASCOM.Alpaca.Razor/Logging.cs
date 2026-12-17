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

using Microsoft.Extensions.Logging;
using System.Net;

namespace ASCOM.Alpaca
{
    public class Logging
    {
        private static ILogger? _log;
        private static AscomLoggerAdapter? _adapter;

        /// <summary>
        /// Returns an ASCOM ILogger adapter wrapping the current MEL logger.
        /// Used by ASCOM discovery components that require ASCOM.Common.Interfaces.ILogger.
        /// </summary>
        internal static ASCOM.Common.Interfaces.ILogger? Log => _adapter;

        public static void AttachLogger(ILogger log)
        {
            _log = log;
            _adapter = new AscomLoggerAdapter(log);
        }

        public static void LogError(string message)
        {
            try
            {
                if (_log != null)
                    _log.LogError(message);
                else
                    Console.Error.WriteLine($"[ERROR] {message}");
            }
            catch
            {
                //Log should never throw.
            }
        }

        public static void LogVerbose(string message)
        {
            try
            {
                if (_log != null)
                    _log.LogDebug(message);
                else
                    Console.WriteLine($"[DEBUG] {message}");
            }
            catch
            {
                //Log should never throw.
            }
        }

        public static void LogWarning(string message)
        {
            try
            {
                if (_log != null)
                    _log.LogWarning(message);
                else
                    Console.WriteLine($"[WARN] {message}");
            }
            catch
            {
                //Log should never throw.
            }
        }

        internal static void LogAPICall(IPAddress remoteIpAddress, string request, uint clientID, uint clientTransactionID, uint transactionID)
        {
            LogVerbose($"Transaction: {transactionID} - {remoteIpAddress} ({clientID}, {clientTransactionID}) requested {request}");
        }
    }
}
