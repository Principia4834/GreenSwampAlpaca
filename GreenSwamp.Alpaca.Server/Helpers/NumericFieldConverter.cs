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

using System.Collections.Concurrent;
using System.Globalization;
using MudBlazor;
using MudBlazor.Utilities.Exceptions;

namespace GreenSwamp.Alpaca.Server.Helpers
{
    /// <summary>
    /// Converter for <c>MudNumericField&lt;double&gt;</c> that accepts either "," or "." as the decimal
    /// separator and never treats either as a thousands separator.
    /// MudBlazor's default converter parses with <see cref="NumberStyles.Any"/>, which would read "1,5" as 15.
    /// Instances are stateless and cached, so they are safe to share between components.
    /// </summary>
    public sealed class NumericFieldConverter : IReversibleConverter<double, string?>
    {
        private static readonly ConcurrentDictionary<(bool Invariant, string? Format), NumericFieldConverter> Cache = new();

        private readonly bool _invariantDisplay;
        private readonly string? _format;

        private NumericFieldConverter(bool invariantDisplay, string? format)
        {
            _invariantDisplay = invariantDisplay;
            _format = format;
        }

        /// <summary>Displays using the regional decimal separator (configuration values).</summary>
        public static NumericFieldConverter Localized(string? format = null) =>
            Cache.GetOrAdd((false, format), key => new NumericFieldConverter(key.Invariant, key.Format));

        /// <summary>Always displays "." (latitude, longitude, UTC offset, axis angles).</summary>
        public static NumericFieldConverter Invariant(string? format = null) =>
            Cache.GetOrAdd((true, format), key => new NumericFieldConverter(key.Invariant, key.Format));

        public string? Convert(double input)
        {
            var culture = _invariantDisplay ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture;
            return input.ToString(_format, culture);
        }

        public double ConvertBack(string? input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return 0d;
            }

            if (CoordinateParser.TryParseDecimal(input.Trim(), out var value))
            {
                return value;
            }

            throw new ConversionException("Converter_InvalidNumber");
        }
    }
}
