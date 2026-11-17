# ----------------------------------------------------------
# M1. Actividad Agentes Aspiradoras
#
# Autores:
# A01754754 Alexis Maximiliano Alva Martínez
# A01754717 Néstor Daniel Huidobro Aguilar
# ----------------------------------------------------------

"""Experimentos, estadísticas y gráficas de limpieza."""
import matplotlib.pyplot as plt
import pandas as pd
import seaborn as sns
import mesa

from model import ModeloLimpieza

def graficar(datos, columna, etiqueta, titulo, archivo):
    """Guarda una gráfica de los resultados."""

    plt.figure()

    g = sns.pointplot(
        data=datos,
        x="num_agentes",
        y=columna,
        linestyle="None"
    )

    g.set(
        xlabel="Número de agentes",
        ylabel=etiqueta,
        title=titulo
    )

    g.figure.savefig(archivo)
    plt.close(g.figure)


if __name__ == "__main__":

    # Configuración del experimento
    params = {
        "ancho": 10,
        "alto": 10,
        "num_agentes": [1, 2, 4, 8, 16, 32,64],
        "porcentaje_sucio": 0.3,
        "tiempo_maximo": 1000
    }

    # 30 repeticiones por configuración
    semillas = list(range(30))

    results = mesa.batch_run(
        ModeloLimpieza,
        parameters=params,
        rng=semillas,
        max_steps=params["tiempo_maximo"],
        number_processes=1,
        data_collection_period=-1,
        display_progress=True
    )

    # Organizar los resultados
    results_df = pd.DataFrame(results)

    # Una fila por corrida (el agente 1 siempre existe)
    results_filtered = results_df[
        results_df.AgentID == 1
    ]

    resumen = results_filtered[
        [
            "num_agentes",
            "Step",
            "Porcentaje_limpio",
            "Movimientos"
        ]
    ].copy()

    # Verificar las ejecuciones completadas
    resumen["Termino_limpio"] = (
        resumen["Porcentaje_limpio"] == 100
    )

    resumen.to_csv("resultados.csv", index=False)

    # Calcular promedios
    tabla = resumen.groupby("num_agentes").agg(
        Tiempo=("Step", "mean"),
        Porcentaje_limpio=("Porcentaje_limpio", "mean"),
        Movimientos=("Movimientos", "mean"),
        Corridas_limpias=("Termino_limpio", "sum")
    ).round(1)

    print(tabla)
    tabla.to_csv("tabla_resumen.csv")

    # Gráfica 1: Tiempo de limpieza
    graficar(
        resumen,
        "Step",
        "Tiempo (pasos)",
        "Tiempo de limpieza vs. número de agentes",
        "tiempo_vs_agentes.png"
    )

    # Gráfica 2: Movimientos
    graficar(
        resumen,
        "Movimientos",
        "Movimientos totales",
        "Movimientos vs. número de agentes",
        "movimientos_vs_agentes.png"
    )

    # Gráfica 3: Porcentaje limpio
    graficar(
        resumen,
        "Porcentaje_limpio",
        "Celdas limpias al final (%)",
        "Porcentaje limpio vs. número de agentes",
        "limpio_vs_agentes.png"
    )
    