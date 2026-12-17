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

using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.Globalization;

namespace ASCOM.Alpaca.Razor
{
    internal sealed class ClientTransactionIdModelBinderProvider : IModelBinderProvider
    {
        private static readonly IModelBinder Binder = new ClientTransactionIdModelBinder();

        public IModelBinder? GetBinder(ModelBinderProviderContext context)
        {
            var source = context.BindingInfo.BindingSource;
            return context.Metadata.ModelType == typeof(uint) &&
                context.Metadata.ParameterName == "ClientTransactionID" &&
                (source == BindingSource.Query || source == BindingSource.Form)
                ? Binder
                : null;
        }

        private sealed class ClientTransactionIdModelBinder : IModelBinder
        {
            public Task BindModelAsync(ModelBindingContext bindingContext)
            {
                var value = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
                uint transactionId = 0;
                if (value != ValueProviderResult.None)
                {
                    bindingContext.ModelState.SetModelValue(bindingContext.ModelName, value);
                    if (!uint.TryParse(value.FirstValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out transactionId))
                    {
                        Logging.LogVerbose("Invalid Alpaca ClientTransactionID; using 0.");
                    }
                }

                bindingContext.Result = ModelBindingResult.Success(transactionId);
                return Task.CompletedTask;
            }
        }
    }
}
