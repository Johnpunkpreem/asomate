package local.camaraj7;

/** Reparte un espacio en cuadros que lo llenan entero, uno por camara. */
final class Grid {
    private Grid() {}

    /**
     * @param gap linea entre cuadros
     * @return por cada cuadro: izquierda, arriba, ancho y alto
     */
    static int[][] cells(int width, int height, int count, int gap) {
        int[][] cells = new int[count][];
        int columns = columns(width, height, count);
        int rows = (count + columns - 1) / columns;
        for (int i = 0; i < count; i++) {
            int row = i / columns;
            int column = i % columns;
            // Si en la ultima fila sobra lugar, sus cuadros se ensanchan.
            int inRow = Math.min(columns, count - row * columns);
            int left = (width + gap) * column / inRow;
            int top = (height + gap) * row / rows;
            cells[i] = new int[] {left, top,
                    Math.max(1, (width + gap) * (column + 1) / inRow - gap - left),
                    Math.max(1, (height + gap) * (row + 1) / rows - gap - top)};
        }
        return cells;
    }

    /** Las columnas con las que un video 16:9 se ve mas grande. */
    private static int columns(int width, int height, int count) {
        int best = 1;
        double bestScale = 0;
        for (int columns = 1; columns <= count; columns++) {
            int rows = (count + columns - 1) / columns;
            double scale = Math.min(width / 16.0 / columns, height / 9.0 / rows);
            // Con un tamano casi igual se prefiere a lo ancho.
            if (scale < bestScale * 0.98) continue;
            best = columns;
            bestScale = Math.max(scale, bestScale);
        }
        return best;
    }
}
