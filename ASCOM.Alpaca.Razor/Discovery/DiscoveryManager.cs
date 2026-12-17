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

// Ignore Spelling: ipv

using ASCOM.Alpaca.Discovery;
using ASCOM.Common.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;

namespace ASCOM.Alpaca
{
    [UnsupportedOSPlatform("browser")]
    public static class DiscoveryManager
    {
        public static Responder DiscoveryResponder
        {
            get;
            private set;
        }

        public static bool IsRunning => !DiscoveryResponder?.Disposed ?? false;

        public static List<IPAddress> AdapterAddress
        {
            get
            {
                List<IPAddress> Addresses = [];
                NetworkInterface[] adapters = NetworkInterface.GetAllNetworkInterfaces();
                foreach (NetworkInterface adapter in adapters)
                {
                    try
                    {
                        //Do not try and use non-operational adapters
                        if (adapter.OperationalStatus != OperationalStatus.Up)
                            continue;

                        IPInterfaceProperties adapterProperties = adapter.GetIPProperties();
                        if (adapterProperties == null)
                            continue;

                        UnicastIPAddressInformationCollection uniCast = adapterProperties.UnicastAddresses;
                        if (uniCast.Count > 0)
                        {
                            foreach (UnicastIPAddressInformation uni in uniCast)
                            {
                                try
                                {
                                    if (uni.Address.AddressFamily != AddressFamily.InterNetwork && uni.Address.AddressFamily != AddressFamily.InterNetworkV6)
                                        continue;

                                    Addresses.Add(uni.Address);
                                }
                                catch (Exception ex)
                                {
                                    Logging.LogError($"Failed to read adapter address with error {ex.Message}");
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Logging.LogError($"Failed to read network adapter with error {ex.Message}");
                    }
                }
                return Addresses;
            }
        }

        public static void Start()
        {
            if (DeviceManager.Configuration.AllowDiscovery)
            {
                Logging.LogVerbose("Starting discovery responder from defaults");

                DiscoveryResponder = new Responder(DeviceManager.Configuration.ServerPort, true, false, Logging.Log)
                {
                    AllowRemoteAccess = DeviceManager.Configuration.AllowRemoteAccess,
                    LocalRespondOnlyToLocalHost = DeviceManager.Configuration.LocalRespondOnlyToLocalHost
                };
            }
        }

        public static void Start(int port, bool localHostOnly, bool ipv6)
        {
            if (DeviceManager.Configuration.AllowDiscovery)
            {
                Logging.LogVerbose($"Starting Discovery on port: 32227");

                if (!Dns.GetHostAddresses(Dns.GetHostName()).Any(o => o.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6))
                {
                    ipv6 = false;
                }

                DiscoveryResponder = new Responder(port, true, ipv6, Logging.Log)
                {
                    AllowRemoteAccess = !localHostOnly,
                    LocalRespondOnlyToLocalHost = DeviceManager.Configuration.LocalRespondOnlyToLocalHost
                };
            }
        }

        public static void Stop()
        {
            DiscoveryResponder.Dispose();
        }
    }
}