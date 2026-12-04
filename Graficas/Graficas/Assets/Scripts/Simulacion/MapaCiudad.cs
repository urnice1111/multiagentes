using System.Collections.Generic;
using UnityEngine;

public static class MapaCiudad
{
    static readonly string[] Filas =
    {
        "####vvMM^^################vvvM^^^P####",
        "####vvMM^^P###############vvvM^^^#####",
        "####vvMM^^################vvv<^^^#####",
        "####vvMM^^###############Pvvv>^^^#####",
        "####vv--^^################vvvM^^^#####",
        "###PvvMM^^#########-------vvvM^^^#####",
        "####vvMM^^#########|######vvvM^^^#####",
        "#P##vv<<^^-----####|P#####vvvM^^^#####",
        "<<<<vv<<^^####|####|######vvvM^^^P####",
        "<<<<vvMM^^P###|####|######vvvM^^^#####",
        "MMMMvvMM^^####|P###|######vvvM^^^#####",
        "MMMMvv>>^^----------------vvvM^^^<<<<<",
        ">>>>vv>>^^####|####|##P###vvvM^^^>>>*>",
        ">>>>vvMM^^####|####|######vvvM^^^###P#",
        "####vvMM^^####|####|######vvv<^^^#####",
        "####vvMM^^####|####|######vvv>^^^#####",
        "###Pvv>>^^####|####|#####PvvvM^^^#####",
        "####vvMM^^#P##|#P##|#P####vvvM^^^<<<<<",
        "#P##vvMM^^<<<<<<<<<<<<<<<<vvvM^^^<<<<<",
        "----vvMM^^<<<<<<<<<<<<<<<<vvvM^^^>>>>>",
        "####vvMM^^>>>>>>>>>>>>>>>>vvvM^^^>>>>>",
        "####vv<<^^>>>>>>>>>>>>>>>>vvvM^^^###P#",
        "####vvMM^^#P##|##P#|####P#vvvM^^^P####",
        "####vvMM^^####|####|######vvvM^^^#####",
        "####vvMM^^####|####|#####PvvvM^^^#####",
        "####vvMM^^P###|####|######vvvM^^^#####",
        "####vvMM^^####|####|######vvvM^^^#####",
        "####vvvM^^####|####|######vvv<^^^#####",
        "###PvvvM^^---------|######vvv>^^^#####",
        "####vvvM^^######P##|######vvvM^^^#####",
        "#####vvM^^#########|------vvvM^^^#####",
        "#####vvM^^#########|######vvvM^^^#####",
        "#####vvM^^#########|######vvvM^^^#####",
        "#####vvM^^#########|P####PvvvM^^^#####",
        "#####vvM^^P########|######vvvM^^^#####",
        "#####vvM^^#########|######vvvM^^^#####",
        "#####vvM^^####------------vvvM^^^#####",
        "#####vvM^^###P|####|######vvvM^^^#####",
        "#####vvM^^####|####|######vvvM^^^#####",
        "#####vvM^^####|####|######vvvM^^^P####",
        "#####vvM^^####|###P|#####PvvvM^^^#####",
        "#####vvM^^####|####|######vvvM^^^#####",
        "#####vvM^^####|####|######vvvM^^^#####",
        "#####vvM^^####|####|######vvvM^^^#####",
        "#####vvM^^----------------vvv>^^^<<<<<",
        "#####vvM^^----------------vvv>^^^>>>*>",
        "#####vvM^^#######P########vvv<^^^###P#",
        "#####vvM^^################vvv<^^^#####",
        "#####vvM^^P########|------vvvM^^^#####",
        "####PvvM^^#########|------vvvM^^^#####",
        "#####vvM^^#########|#P####vvvM^^^#####",
        "#####vvM^^#########|#####PvvvM^^^#####",
        "#####vvM^^----------######vvvM^^^#####",
        "#####vvM^^################vvvM^^^#####",
    };

    static Dictionary<Vector2Int, Vector3> carriles;

    public static int Columnas => Filas[0].Length;
    public static int Renglones => Filas.Length;

    public static bool Carril(Vector2Int celda, out Vector3 direccion)
    {
        if (carriles == null) Cargar();
        return carriles.TryGetValue(celda, out direccion);
    }

    public static bool MismoCarril(Vector2Int celda, Vector3 direccion) =>
        Carril(celda, out var d) && Vector3.Dot(d, direccion) > 0.9f;

    static void Cargar()
    {
        carriles = new Dictionary<Vector2Int, Vector3>();
        for (int r = 0; r < Filas.Length; r++)
            for (int c = 0; c < Filas[r].Length; c++)
            {
                Vector3 d;
                switch (Filas[r][c])
                {
                    case '^': d = Vector3.forward; break;
                    case 'v': d = Vector3.back; break;
                    case '>': d = Vector3.right; break;
                    case '<': d = Vector3.left; break;
                    default: continue;
                }
                carriles[new Vector2Int(c, Filas.Length - 1 - r)] = d;
            }
    }
}
