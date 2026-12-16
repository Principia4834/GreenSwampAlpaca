/* Copyright(C) 2019-2026 Rob Morgan (robert.morgan.e@gmail.com)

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
namespace GreenSwamp.Alpaca.MountControl.Pec;

/// <summary>
/// Solves small dense systems of linear equations by Gaussian elimination with partial pivoting: enough for the
/// normal equations of a least squares fit of a dozen terms, with no numerical library.
/// </summary>
public static class LinearSolver
{
    /// <summary>Solves <c>a·x = b</c>.</summary>
    /// <param name="a">A square matrix; not changed.</param>
    /// <param name="b">The right hand side; not changed.</param>
    /// <returns>The solution.</returns>
    /// <exception cref="ArgumentException">The sizes do not agree.</exception>
    /// <exception cref="InvalidOperationException">The matrix is singular, or nearly so.</exception>
    public static double[] Solve(double[,] a, double[] b)
    {
        var n = b.Length;
        if (a.GetLength(0) != n || a.GetLength(1) != n)
            throw new ArgumentException("The matrix must be square and as large as the right hand side");
        var m = (double[,])a.Clone();
        var x = (double[])b.Clone();
        // What counts as zero, against the largest number in the matrix.
        var largest = 0.0;
        foreach (var value in m) largest = Math.Max(largest, Math.Abs(value));
        var tiny = Math.Max(largest, 1) * 1e-12;

        for (var column = 0; column < n; column++)
        {
            var pivot = column;
            for (var row = column + 1; row < n; row++)
                if (Math.Abs(m[row, column]) > Math.Abs(m[pivot, column])) pivot = row;
            if (Math.Abs(m[pivot, column]) < tiny)
                throw new InvalidOperationException("The equations have no single solution");
            if (pivot != column)
            {
                for (var k = column; k < n; k++) (m[column, k], m[pivot, k]) = (m[pivot, k], m[column, k]);
                (x[column], x[pivot]) = (x[pivot], x[column]);
            }
            for (var row = column + 1; row < n; row++)
            {
                var factor = m[row, column] / m[column, column];
                if (factor == 0) continue;
                for (var k = column; k < n; k++) m[row, k] -= factor * m[column, k];
                x[row] -= factor * x[column];
            }
        }
        for (var row = n - 1; row >= 0; row--)
        {
            var sum = x[row];
            for (var k = row + 1; k < n; k++) sum -= m[row, k] * x[k];
            x[row] = sum / m[row, row];
        }
        return x;
    }
}
