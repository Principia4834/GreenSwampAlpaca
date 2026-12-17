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

using System;
using System.Security.Cryptography;

namespace ASCOM.Alpaca
{
    public static class Hash
    {
        internal const int iters = 100_000; // Increased for better security
        internal const int salt_length = 16;
        internal const int key_length = 32; // SHA256 output size

        public static string GetStoragePassword(string password)
        {
            byte[] salt = RandomNumberGenerator.GetBytes(salt_length);

            byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, iters, HashAlgorithmName.SHA256, key_length);

            byte[] hashBytes = new byte[key_length + salt_length];
            Array.Copy(salt, 0, hashBytes, 0, salt_length);
            Array.Copy(hash, 0, hashBytes, salt_length, key_length);

            return Convert.ToBase64String(hashBytes);
        }

        public static bool Validate(string stored, string password)
        {
            try
            {
                byte[] hashBytes = Convert.FromBase64String(stored);

                byte[] salt = new byte[salt_length];

                Array.Copy(hashBytes, 0, salt, 0, salt_length);
                byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, iters, HashAlgorithmName.SHA256, key_length);
                bool same = true;

                for (int i = 0; i < key_length; i++)
                    if (hashBytes[i + salt_length] != hash[i])
                        same = false;

                return same;
            }
            catch (Exception ex)
            {
                Logging.LogError(ex.Message);
            }
            return false;
        }
    }
}