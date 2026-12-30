package local.camaraj7;

/** Cuanto girar el contenido para verlo en horizontal sin girar la pantalla. */
final class Tilt {
    private Tilt() {}

    /**
     * @param wide  la pantalla ya esta en horizontal
     * @param shown giro actual de la pantalla, en cuartos de vuelta (Surface.ROTATION_*)
     * @param held  como esta puesto el aparato, 0 a 359 en sentido del reloj, o -1 si no se sabe
     * @param now   giro que ya tiene el contenido
     * @return grados en sentido del reloj, 0 a 270
     */
    static int content(boolean wide, int shown, int held, int now) {
        // Con la pantalla ya en horizontal: derecho o de cabeza. En vertical: a un lado o al otro.
        int one = wide ? 0 : 90;
        int two = one + 180;
        if (held >= 0) {
            int upright = Math.floorMod(-held - shown * 90, 360);
            if (distance(upright, one) <= 60) return one;
            if (distance(upright, two) <= 60) return two;
        }
        return now == two ? two : one;
    }

    private static int distance(int a, int b) {
        int d = Math.floorMod(a - b, 360);
        return Math.min(d, 360 - d);
    }
}
