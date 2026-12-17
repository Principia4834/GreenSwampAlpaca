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

namespace GreenSwamp.Alpaca.Server.Services
{
    public class FloatingWindowManager
    {
        public event Action? OnStateChanged;

        public bool IsVisible { get; private set; }
        public double X { get; private set; } = 100;
        public double Y { get; private set; } = 100;
        public double Width { get; private set; } = 400;
        public double Height { get; private set; } = 300;

        public string Title { get; private set; } = "Persistent Tool Window";
        public string ContentText { get; private set; } = string.Empty;

        public void Open()
        {
            IsVisible = true;
            Notify();
        }

        public void Open(string title, string contentText)
        {
            Title = title;
            ContentText = contentText;
            IsVisible = true;
            Notify();
        }

        public void Close()
        {
            IsVisible = false;
            Notify();
        }

        public void UpdatePosition(double x, double y)
        {
            X = x;
            Y = y;
            Notify();
        }

        public void UpdateSize(double width, double height)
        {
            Width = Math.Max(200, width);
            Height = Math.Max(150, height);
            Notify();
        }

        private void Notify() => OnStateChanged?.Invoke();
    }
}