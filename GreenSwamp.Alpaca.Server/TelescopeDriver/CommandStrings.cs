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

using ASCOM;
using GreenSwamp.Alpaca.MountControl;
using GreenSwamp.Alpaca.Settings.Models;

namespace GreenSwamp.Alpaca.Server.TelescopeDriver
{
    internal class CommandStrings
    {
        public static string ProcessCommand(Alpaca.MountControl.Mount mount, string command, bool raw)
        {
            command = command.Trim();
            CheckIsMountRunning(mount, "NotConnectedException in CommandStrings/ProcessCommand");
            //if (raw) { throw new DriverException("Raw param error"); }
            if (command.Length < 2) { throw new DriverException("Command length error"); }
            if (!command.Contains(":")) { throw new DriverException("Command colon error"); }

            // case statement for the mount commands
            switch (command.Substring(0, 2))
            {
                case ":O":// Trigger Snap Port
                    if (command.Length != 4) { throw new DriverException("Param Cmd error"); }
                    switch (command.Substring(2, 1))
                    {
                        case "1": //Port 1
                            mount.SnapPort1 = command.Substring(3, 1) switch
                            {
                                // Off
                                "0" => false,
                                // On
                                "1" => true,
                                _ => throw new DriverException("Param error"),
                            };
                            switch (mount.Settings.Mount)
                            {
                                case MountType.Simulator:
                                    mount.SimTasks(MountTaskName.SetSnapPort1);
                                    break;
                                case MountType.SkyWatcher:
                                    mount.SkyTasks(MountTaskName.SetSnapPort1);
                                    break;
                                default:
                                    throw new DriverException("Mount type error");
                            }
                            return mount.SnapPort1Result ? "1" : "0";
                        case "2"://Port 2
                            mount.SnapPort2 = command.Substring(3, 1) switch
                            {
                                // Off
                                "0" => false,
                                // On
                                "1" => true,
                                _ => throw new DriverException("Param 2 error"),
                            };
                            switch (mount.Settings.Mount)
                            {
                                case MountType.Simulator:
                                    mount.SimTasks(MountTaskName.SetSnapPort2);
                                    break;
                                case MountType.SkyWatcher:
                                    mount.SkyTasks(MountTaskName.SetSnapPort2);
                                    break;
                                default:
                                    throw new DriverException("Mount type error");
                            }
                            return mount.SnapPort2Result ? "1" : "0";
                        default:
                            throw new DriverException("Param Port error");
                    }
                default:
                    throw new DriverException("Command not found");
            }
        }

        private static void CheckIsMountRunning(Alpaca.MountControl.Mount mount, string msg)
        {
            if (mount == null || !mount.IsMountRunning)
            {
                throw new NotConnectedException(msg);
            }
        }
    }
}
