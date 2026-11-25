"""Pruebas de la coordinación entre semáforos.

Cómo correrlas (desde la carpeta SistemaMultiagente):
    python3 -m unittest test_coordinacion -v
"""
import unittest

import coordinacion as c
from coordinacion import RolCoordinador, ciclo_de_coordinacion


class SemaforoPrueba(RolCoordinador):
    """Semáforo mínimo solo para las pruebas (el real es el de Ángel)."""
    def __init__(self, acceso):
        self.iniciar_coordinacion(acceso)


def crear_cruce():
    semaforos = [SemaforoPrueba(a) for a in c.ORDEN_ACCESOS]
    return semaforos, {s.acceso: s for s in semaforos}


def verdes_por_eje(semaforos):
    return {c.EJE_DE[s.acceso] for s in semaforos if s.color == "verde"}


class PruebasCoordinacion(unittest.TestCase):

    def test_1_diferente_eta_gana_el_menor(self):
        semaforos, s = crear_cruce()
        s["N"].recibir_solicitud("a1", eta=8, paso=1)
        s["E"].recibir_solicitud("a2", eta=3, paso=1)
        registro = ciclo_de_coordinacion(semaforos, paso=1)
        self.assertEqual(registro["vehiculo_prioritario"], "a2")
        self.assertEqual(registro["coordinador"], "E")
        self.assertEqual(registro["eje_prioritario"], "EO")

    def test_2_mismo_eta_desempate(self):
        # Mismo ETA: gana el que lleva más tiempo esperando.
        # (El cruce está ocupado en los pasos 1 y 2, así que nadie recibe verde.)
        semaforos, s = crear_cruce()
        for paso in (1, 2):
            s["E"].recibir_solicitud("viejo", eta=5, paso=paso)
            ciclo_de_coordinacion(semaforos, paso, cruce_ocupado=True)
        s["N"].recibir_solicitud("nuevo", eta=5, paso=3)
        s["E"].recibir_solicitud("viejo", eta=5, paso=3)
        self.assertEqual(ciclo_de_coordinacion(semaforos, paso=3)["coordinador"], "E")
        # Mismo ETA y misma espera: gana el orden fijo (N antes que E).
        semaforos, s = crear_cruce()
        s["E"].recibir_solicitud("x", eta=5, paso=1)
        s["N"].recibir_solicitud("y", eta=5, paso=1)
        ciclo_de_coordinacion(semaforos, paso=1)
        self.assertEqual([x.acceso for x in semaforos if x.es_coordinador], ["N"])

    def test_3_sin_solicitudes_queda_en_amarillo(self):
        semaforos, _ = crear_cruce()
        for paso in range(1, 6):
            registro = ciclo_de_coordinacion(semaforos, paso)
        self.assertIsNone(registro["eje_prioritario"])
        self.assertEqual({x.color for x in semaforos}, {"amarillo"})
        self.assertEqual(sum(x.es_coordinador for x in semaforos), 1)

    def test_4_purga_de_solicitudes(self):
        semaforos, s = crear_cruce()
        s["N"].recibir_solicitud("viejo", eta=4, paso=1)        # ya no se actualiza
        s["N"].recibir_solicitud("fantasma", eta=4, paso=1)     # desaparece de la simulación
        s["N"].recibir_solicitud("cruzo", eta=1, paso=1)        # avisa que cruzó
        s["N"].retirar_solicitud("cruzo", paso=2)
        for paso in range(1, 7):
            s["N"].recibir_solicitud("esperando", eta=0, paso=paso)   # sigue esperando
            if paso < 3:
                s["N"].recibir_solicitud("fantasma", eta=4, paso=paso)
            activos = {"viejo", "esperando"} if paso >= 3 else None
            ciclo_de_coordinacion(semaforos, paso, vehiculos_activos=activos)
        motivos = {vid: motivo for _, vid, motivo in s["N"].purgadas}
        self.assertEqual(motivos["cruzo"], "cruzó")
        self.assertEqual(motivos["fantasma"], "desapareció")
        self.assertEqual(motivos["viejo"], "sin actualizar")
        self.assertIn("esperando", s["N"].solicitudes)          # no se borra al que espera

    def test_5_vehiculos_en_ambos_ejes_se_turnan(self):
        semaforos, s = crear_cruce()
        ejes_con_verde = set()
        for paso in range(1, 60):
            s["N"].recibir_solicitud("n1", eta=0, paso=paso)
            s["E"].recibir_solicitud("e1", eta=0, paso=paso)
            ciclo_de_coordinacion(semaforos, paso)
            ejes_con_verde |= verdes_por_eje(semaforos)
        self.assertEqual(ejes_con_verde, {"NS", "EO"})

    def test_6_nunca_verdes_incompatibles(self):
        import random
        aleatorio = random.Random(7)
        semaforos, s = crear_cruce()
        anterior = None
        for paso in range(1, 500):
            for acceso in c.ORDEN_ACCESOS:
                if aleatorio.random() < 0.3:
                    s[acceso].recibir_solicitud(f"{acceso}{paso}", aleatorio.randint(0, 10), paso)
            ciclo_de_coordinacion(semaforos, paso, cruce_ocupado=aleatorio.random() < 0.2)
            self.assertLessEqual(len(verdes_por_eje(semaforos)), 1, f"paso {paso}")
            actual = semaforos[0].programa
            # Nunca se salta de verde de un eje a verde del otro sin transición.
            if anterior and anterior["fase"] == "verde" and actual["fase"] == "verde":
                self.assertEqual(anterior["eje"], actual["eje"])
            anterior = actual
        # El participante rechaza una propuesta peligrosa.
        mala = {"fase": "verde", "eje": "EO", "siguiente": None, "inicio": 0}
        semaforos[1].programa = {"fase": "verde", "eje": "NS", "siguiente": None, "inicio": 0}
        ok, _ = semaforos[1].validar_propuesta(mala, cruce_ocupado=False)
        self.assertFalse(ok)

    def test_7_espera_excesiva_cambia_prioridad(self):
        semaforos, s = crear_cruce()
        cambio = None
        for paso in range(1, 60):
            # Flujo constante en el norte con ETA más chico (siempre llega un coche nuevo).
            s["N"].recibir_solicitud(f"n{paso}", eta=0, paso=paso)
            # Un coche en el este con ETA más grande que espera mucho.
            s["E"].recibir_solicitud("lento", eta=3, paso=paso)
            ciclo_de_coordinacion(semaforos, paso)
            if s["E"].color == "verde":
                cambio = paso
                break
        self.assertIsNotNone(cambio, "el este nunca recibió verde")
        self.assertGreaterEqual(cambio, c.ESPERA_MAXIMA)


class PruebaDatosUnity(unittest.TestCase):
    def test_formato_json(self):
        import json
        semaforos, s = crear_cruce()
        s["S"].recibir_solicitud("a", 2, 1)
        ciclo_de_coordinacion(semaforos, 1)
        datos = c.estado_para_unity(semaforos, 1)
        json.dumps(datos)
        self.assertEqual(datos["coordinador"], "S")
        self.assertEqual(len(datos["semaforos"]), 4)


if __name__ == "__main__":
    unittest.main()
