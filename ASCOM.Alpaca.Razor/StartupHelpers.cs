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

// Ignore Spelling: Behavoir

using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerUI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace ASCOM.Alpaca.Razor
{
    [UnsupportedOSPlatform("browser")]
    public static class StartupHelpers
    {
        public static void ConfigureSwagger(IServiceCollection services, string host_xml_file)
        {
            if (DeviceManager.Configuration.RunSwagger)
            {
                services.AddSwaggerGen(c =>
                {

                    c.SwaggerDoc("Alpaca", new OpenApiInfo { Title = $"Alpaca JSON API Specification", Description = "The Alpaca JSON API Specification. You can find the Alpaca HTML Specification and the Configuration File Management API in the drop down. Please note that the Alpaca API documentation on the ASCOM website is the canonical version. RThis is currently provided only for testing.", Version = "v1" });
                    c.SwaggerDoc("AlpacaSetup", new OpenApiInfo { Title = $"Alpaca HTTP Configuration Specification", Description = "Alpaca HTML Setup API - These are used to give the end user a GUI to configure device specific settings.", Version = "v1" });
                    c.SwaggerDoc("Authorisation", new OpenApiInfo { Title = "GreenSwamp Alpaca — Authorisation API", Description = "Cookie-based login and logout endpoints for the GreenSwamp Alpaca Blazor server application. These endpoints authenticate users against the configured GreenSwamp user store and issue or clear the ASP.NET Core session cookie that controls access to the web UI. They are not part of the ASCOM Alpaca protocol.", Version = "v1" });
                    c.SwaggerDoc("Config", new OpenApiInfo { Title = "Configuration File Management API", Description = "REST API for managing all GreenSwamp Alpaca configuration files. Supports CRUD, upload, and download for monitor, server, observatory, Alpaca device, and per-device settings.", Version = "v1" });
                    c.SwaggerDoc("PEC", new OpenApiInfo { Title = "Periodic Error Correction API", Description = "REST API for software PEC and PPEC on a mount: status, saved models (JSON and EQMOD import/export), playback and PPEC control. Not part of the ASCOM Alpaca protocol.", Version = "v1" });



                    if (File.Exists(host_xml_file))
                    {
                        c.IncludeXmlComments(host_xml_file);
                    }
                    else
                    {
                        Logging.LogWarning("Failed to find simulator xml documentation.");
                    }

                    if (File.Exists(Path.Combine(AppContext.BaseDirectory, "ASCOM.Common.xml")))
                    {
                        string xmlPath = Path.Combine(AppContext.BaseDirectory, "ASCOM.Common.xml");

                        c.IncludeXmlComments(xmlPath);
                    }
                    else
                    {
                        Logging.LogWarning("Failed to find ASCOM.Common xml documentation.");
                    }

                    if (File.Exists(Path.Combine(AppContext.BaseDirectory, "ASCOM.Alpaca.Razor.xml")))
                    {
                        string xmlPath = Path.Combine(AppContext.BaseDirectory, "ASCOM.Alpaca.Razor.xml");

                        c.IncludeXmlComments(xmlPath);
                    }
                    else
                    {
                        Logging.LogWarning("Failed to find ASCOM.Alpaca.Razor xml documentation.");
                    }

                    c.EnableAnnotations();
                    c.SchemaFilter<SwaggerExcludeFilter>();
                    c.MapType<uint>(() => new OpenApiSchema { Type = "integer", Format = "uint32", Minimum = 0, Maximum = 4294967295 });
                    // Use fully-qualified type names as schema IDs to avoid collisions between
                    // types with identical simple names across different namespaces
                    // (e.g. GreenSwamp.Alpaca.Settings.Models.ValidationResult vs System.ComponentModel.DataAnnotations.ValidationResult).
                    c.CustomSchemaIds(t => t.FullName);
                });
            }
        }

        public static void ConfigureSwagger(IApplicationBuilder app)
        {
            if (DeviceManager.Configuration.RunSwagger)
            {
                app.UseSwagger();
                app.UseSwaggerUI(c =>
                {
                    c.SwaggerEndpoint("/swagger/Alpaca/swagger.json", $"Alpaca JSON Endpoints - v1");
                    c.SwaggerEndpoint("/swagger/AlpacaSetup/swagger.json", $"Alpaca HTML Endpoints - v1");
                    c.SwaggerEndpoint("/swagger/Authorisation/swagger.json", "Authorisation Endpoints");
                    c.SwaggerEndpoint("/swagger/Config/swagger.json", "Configuration File Management API");
                    c.SwaggerEndpoint("/swagger/PEC/swagger.json", "Periodic Error Correction API");
                    c.DocExpansion(DocExpansion.None);
                });
            }
        }

        public static void ConfigureAlpacaAPIBehavoir(IServiceCollection services)
        {
            //Add MVC
            services.AddMvc(options =>
                options.ModelBinderProviders.Insert(0, new ClientTransactionIdModelBinderProvider()));

            //Do not automatically change JSON to Camel Case
            services.AddControllers().AddJsonOptions(options => options.JsonSerializerOptions.PropertyNamingPolicy = null);

            //Skip null entries, this should just be the optional driver exception
            services.AddControllers().AddJsonOptions(options => options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);

            // Force API Validation errors to return HTTP 400, BadRequest
            services.Configure<ApiBehaviorOptions>(options =>
            {
                options.InvalidModelStateResponseFactory = context =>
                {
                    string ErrorMessage = "Unknown Error";
                    string ResourceMessage = "Unknown Resource";

                    try
                    {
                        ErrorMessage = context.ModelState.Values.First(m => m.ValidationState == Microsoft.AspNetCore.Mvc.ModelBinding.ModelValidationState.Invalid).Errors.First().ErrorMessage;
                    }
                    catch (Exception ex)
                    {
                        Logging.LogError(ex.Message);
                    }

                    try
                    {
                        ResourceMessage = context.HttpContext.Request.Path;
                    }
                    catch (Exception ex)
                    {
                        Logging.LogError(ex.Message);
                    }

                    var message = $"A data validation error occurred for request {ResourceMessage} with error message <{ErrorMessage}>. See https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.1.";

                    Logging.LogError(message);

                    return new BadRequestObjectResult(message);
                };
            });
        }

        public static void ConfigureAlpacaAPIBehavoir(WebApplication app)
        {
            app.MapControllers();
        }

        public static void ConfigureDiscovery(IApplicationBuilder app)
        {
            int port = DeviceManager.Configuration.ServerPort;

            //Parse out addresses for the server and start discovery on IPv4 / IPv6 based on which addresses are in use
            try
            {
                var serverAddressesFeature = app.ServerFeatures.Get<IServerAddressesFeature>();

                var Addresses = serverAddressesFeature.Addresses.ToArray();

                if (serverAddressesFeature.Addresses.Count > 0)
                {
                    var serverAddress = serverAddressesFeature.Addresses.First();
                    bool localHostOnly = false;
                    bool ipv6 = false;

                    if (Uri.TryCreate(serverAddress, UriKind.RelativeOrAbsolute, out Uri serverUri))
                    {
                        try
                        {
                            port = serverUri.Port;
                            if (serverUri.Host.ToLowerInvariant().Contains("localhost") || IPAddress.IsLoopback(IPAddress.Parse(serverUri.Host)))
                            {
                                localHostOnly = true;

                                if (IPAddress.TryParse(serverUri.Host, out IPAddress address))
                                {
                                    if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
                                    {
                                        if (address.IsIPv6LinkLocal)
                                        {
                                            localHostOnly = false;
                                        }
                                        ipv6 = true;
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Logging.LogError(ex.Message);
                        }
                    }
                    else //Invalid Uri, simply parse out port
                    {
                        if (serverAddress.Contains(":"))
                        {
                            if (int.TryParse(serverAddress.Split(':').Last(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int result))
                            {
                                port = result;
                            }
                        }

                        ipv6 = serverAddress.Contains("*") || serverAddress.Contains("+");
                    }

                    DiscoveryManager.Start(port, localHostOnly, ipv6);
                }
                else
                {
                    DiscoveryManager.Start();
                }
            }
            catch (Exception ex)
            {
                Logging.LogError(ex.Message);
            }

        }

        public static void ConfigureAuthentication(IServiceCollection services)
        {
            // configure basic authentication
            services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(
                options =>
                {
                    options.SlidingExpiration = true;
                    options.ExpireTimeSpan = TimeSpan.FromHours(1);
                }
                );

            // configure DI for application services
            services.AddScoped<AuthorizationFilter>();
        }

        public static void ConfigureAuthentication(IApplicationBuilder app)
        {
            //Allow authentication, either Cookie or Basic HTTP Auth
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseCookiePolicy();
        }
    }
}
