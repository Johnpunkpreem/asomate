using System;
using System.Drawing;

namespace Asomate
{
    /// <summary>Reparte un espacio en cuadros que lo llenan entero, uno por camara.</summary>
    static class Grid
    {
        const int Line = 2;

        public static Rectangle[] Cells(int width, int height, int count)
        {
            Rectangle[] cells = new Rectangle[count];
            int columns = Columns(width, height, count);
            int rows = (count + columns - 1) / Math.Max(1, columns);
            for (int i = 0; i < count; i++)
            {
                int row = i / columns;
                // Si en la ultima fila sobra lugar, sus cuadros se ensanchan.
                int inRow = Math.Min(columns, count - row * columns);
                int column = i % columns;
                int left = Edge(width, column, inRow), top = Edge(height, row, rows);
                cells[i] = new Rectangle(left, top,
                    Math.Max(1, Edge(width, column + 1, inRow) - Line - left),
                    Math.Max(1, Edge(height, row + 1, rows) - Line - top));
            }
            return cells;
        }

        /// <summary>Donde empieza cada cuadro; entre uno y otro queda una linea fina.</summary>
        static int Edge(int size, int index, int count)
        {
            return (size + Line) * index / count;
        }

        /// <summary>Las columnas con las que un video 16:9 se ve mas grande.</summary>
        static int Columns(int width, int height, int count)
        {
            int best = 1;
            double bestScale = 0;
            for (int columns = 1; columns <= count; columns++)
            {
                int rows = (count + columns - 1) / columns;
                double scale = Math.Min(width / 16.0 / columns, height / 9.0 / rows);
                // Con un tamano casi igual se prefiere a lo ancho.
                if (scale < bestScale * 0.98) continue;
                best = columns;
                bestScale = Math.Max(scale, bestScale);
            }
            return best;
        }
    }
}
