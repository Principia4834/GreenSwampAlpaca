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

using ASCOM.Common;
using ASCOM.Common.Interfaces;
using MelLoggerExtensions = Microsoft.Extensions.Logging.LoggerExtensions;
using MelILogger = Microsoft.Extensions.Logging.ILogger;
using MelLogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace ASCOM.Alpaca
{
    /// <summary>
    /// Adapts a <see cref="Microsoft.Extensions.Logging.ILogger"/> to the
    /// <see cref="ASCOM.Common.Interfaces.ILogger"/> interface required by ASCOM discovery components.
    /// </summary>
    internal sealed class AscomLoggerAdapter : ASCOM.Common.Interfaces.ILogger
    {
        private readonly MelILogger _inner;

        internal AscomLoggerAdapter(MelILogger inner)
        {
            _inner = inner;
        }

        public LogLevel LoggingLevel { get; set; } = LogLevel.Information;

        public void Log(LogLevel level, string message)
        {
            switch (level)
            {
                case LogLevel.Error:
                    MelLoggerExtensions.LogError(_inner, message);
                    break;
                case LogLevel.Warning:
                    MelLoggerExtensions.LogWarning(_inner, message);
                    break;
                case LogLevel.Information:
                    MelLoggerExtensions.LogInformation(_inner, message);
                    break;
                case LogLevel.Debug:
                    MelLoggerExtensions.LogDebug(_inner, message);
                    break;
                case LogLevel.Verbose:
                    MelLoggerExtensions.LogTrace(_inner, message);
                    break;
                default:
                    MelLoggerExtensions.LogDebug(_inner, message);
                    break;
            }
        }

        public void LogError(string message) => MelLoggerExtensions.LogError(_inner, message);
        public void LogWarning(string message) => MelLoggerExtensions.LogWarning(_inner, message);
        public void LogMessage(string identifier, string message) => MelLoggerExtensions.LogInformation(_inner, "{Identifier} {Message}", identifier, message);
        public void LogInformation(string message) => MelLoggerExtensions.LogInformation(_inner, message);
        public void LogDebug(string message) => MelLoggerExtensions.LogDebug(_inner, message);
        public void LogTrace(string message) => MelLoggerExtensions.LogTrace(_inner, message);
        public void LogVerbose(string message) => MelLoggerExtensions.LogTrace(_inner, message);
        public void SetMinimumLoggingLevel(LogLevel level) => LoggingLevel = level;
    }
}
