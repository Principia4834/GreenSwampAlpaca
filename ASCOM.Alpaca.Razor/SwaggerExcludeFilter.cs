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

using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using System.Linq;

namespace ASCOM.Alpaca
{
    public class SwaggerExcludeFilter : ISchemaFilter
    {
        public void Apply(OpenApiSchema schema, SchemaFilterContext schemaRegistry)
        {
            if (schema?.Properties == null || schemaRegistry.Type == null)
                return;

            // DriverException is part of a response but not part of the Alpaca API
            var excludedProperties = schemaRegistry.Type.GetProperties()
                                         .Where(t => t.Name == "DriverException");

            foreach (var excludedProperty in excludedProperties)
            {
                if (schema.Properties.ContainsKey(excludedProperty.Name))
                    schema.Properties.Remove(excludedProperty.Name);
            }

            var keys = new System.Collections.Generic.List<string>();

            if (schemaRegistry.MemberInfo?.DeclaringType.FullName.Contains("System.") ?? false)
            {
                foreach (var key in schemaRegistry.SchemaRepository.Schemas.Keys)
                {
                    if (!key.Contains("Alpaca"))
                    {
                        keys.Add(key);
                    }

                    if (key.Contains("Exception"))
                    {
                        keys.Add(key);
                    }
                }
            }

            foreach (var key in schemaRegistry.SchemaRepository.Schemas.Keys)
            {
                if (key.Contains("Exception"))
                {
                    keys.Add(key);
                }
            }
            foreach (var key in keys)
            {
                schemaRegistry.SchemaRepository.Schemas.Remove(key);
            }
        }
    }
}
