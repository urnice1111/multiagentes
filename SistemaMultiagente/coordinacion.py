"""
Coordinación entre semáforos (parte de Néstor Daniel Huidobro Aguilar).

Idea general:
- Cada semáforo guarda las solicitudes (ETA) de los vehículos de SU acceso.
- En cada paso los 4 semáforos comparten su mejor solicitud.
- El semáforo con el vehículo prioritario toma el rol de COORDINADOR.
- El coordinador propone un programa de luces (qué eje va en verde).
- Los otros 3 semáforos (PARTICIPANTES) revisan que la propuesta sea segura.
- Si todos confirman, todos guardan el mismo programa y lo aplican.

No hay un controlador central: la decisión la toma uno de los 4 semáforos,
y el rol cambia de semáforo según el tráfico.
"""

from dataclasses import dataclass

# --- Configuración (en pasos de la simulación) ---
ORDEN_ACCESOS = ["N", "E", "S", "O"]   # orden fijo para desempatar
EJE_DE = {"N": "NS", "S": "NS", "E": "EO", "O": "EO"}
VERDE_MINIMO = 5       # pasos mínimos en verde antes de poder cambiar de eje
DURACION_AMARILLO = 2  # pasos en amarillo antes de pasar a rojo
DURACION_TODO_ROJO = 1 # pasos con todo en rojo para despejar el cruce
ESPERA_MAXIMA = 20     # si un vehículo espera esto (sin verde) o más, gana prioridad
VIGENCIA = 3           # si una solicitud no se actualiza en estos pasos, se purga


@dataclass
class Solicitud:
    """Mensaje que manda un vehículo a su semáforo."""
    vehiculo_id: object
    acceso: str          # "N", "S", "E" u "O"
    eta: float           # tiempo estimado de llegada (en pasos)
    primer_reporte: int  # paso en que llegó la primera solicitud
    actualizado: int     # paso de la última actualización
    espera: int = 0      # pasos que lleva esperando SIN verde (para evitar esperas eternas)


def prioridad(solicitud):
    """Llave para ordenar solicitudes: la MÁS PEQUEÑA gana.

    1. Si alguien ya esperó ESPERA_MAXIMA pasos sin verde, va primero (el que más esperó).
    2. Si no, gana el menor ETA.
    3. Empate de ETA: gana el que lleva más tiempo esperando.
    4. Empate total: orden fijo de accesos (N, E, S, O) y luego el id.
    """
    espera = solicitud.espera
    orden = ORDEN_ACCESOS.index(solicitud.acceso)
    if espera >= ESPERA_MAXIMA:
        return (0, -espera, orden, str(solicitud.vehiculo_id))
    return (1, solicitud.eta, -espera, orden, str(solicitud.vehiculo_id))


def colores_del_programa(programa):
    """Traduce el programa a un color por acceso."""
    fase, eje = programa["fase"], programa["eje"]
    colores = {}
    for acceso in ORDEN_ACCESOS:
        if fase == "espera":
            colores[acceso] = "amarillo"           # sin tráfico: amarillo de espera
        elif fase == "todo_rojo":
            colores[acceso] = "rojo"               # despeje del cruce
        elif EJE_DE[acceso] == eje:
            colores[acceso] = "verde" if fase == "verde" else "amarillo"
        else:
            colores[acceso] = "rojo"
    return colores


class RolCoordinador:
    """Mezcla (mixin) que le da a un semáforo el rol de coordinador/participante.

    La clase de semáforo de Ángel puede heredar de esta clase, por ejemplo:
        class Semaforo(mesa.Agent, RolCoordinador): ...
    y llamar a self.iniciar_coordinacion("N") en su __init__.
    El color se aplica con self.cambiar_color(color) si existe; si no, con self.color.
    """

    def iniciar_coordinacion(self, acceso):
        self.acceso = acceso
        self.solicitudes = {}          # vehiculo_id -> Solicitud
        self.es_coordinador = False
        self.programa = {"fase": "espera", "eje": None, "siguiente": None, "inicio": 0}
        self.purgadas = []             # (paso, vehiculo_id, motivo): evidencia para el reporte

    # --- A. Recibir solicitudes ---
    def recibir_solicitud(self, vehiculo_id, eta, paso):
        """Guarda o actualiza el ETA de un vehículo de este acceso."""
        anterior = self.solicitudes.get(vehiculo_id)
        if anterior:                       # ya existía: solo se actualiza el ETA y la hora
            anterior.eta = eta
            anterior.actualizado = paso
        else:
            self.solicitudes[vehiculo_id] = Solicitud(vehiculo_id, self.acceso, eta, paso, paso)

    def retirar_solicitud(self, vehiculo_id, paso, motivo="cruzó"):
        """El vehículo avisa que ya cruzó o que salió de la zona de detección."""
        if self.solicitudes.pop(vehiculo_id, None) is not None:
            self.purgadas.append((paso, vehiculo_id, motivo))

    # --- F. Purgar datos obsoletos ---
    def purgar(self, paso, vehiculos_activos=None):
        """Borra solicitudes que ya no sirven.

        - Vehículo que ya no existe en la simulación (si nos pasan vehiculos_activos).
        - Solicitud que no se actualizó en VIGENCIA pasos.
        Un vehículo que sigue esperando y sigue mandando su ETA NO se borra.
        """
        for vid, sol in list(self.solicitudes.items()):
            if vehiculos_activos is not None and vid not in vehiculos_activos:
                motivo = "desapareció"
            elif paso - sol.actualizado > VIGENCIA:
                motivo = "sin actualizar"
            else:
                continue
            del self.solicitudes[vid]
            self.purgadas.append((paso, vid, motivo))

    def contar_espera(self):
        """Suma 1 paso de espera a cada vehículo de este acceso si su luz NO está en verde."""
        if getattr(self, "color", None) != "verde":
            for sol in self.solicitudes.values():
                sol.espera += 1

    # --- B. Comparar tiempos de llegada ---
    def mejor_solicitud(self, paso):
        """La solicitud más prioritaria de este acceso (o None)."""
        if not self.solicitudes:
            return None
        return min(self.solicitudes.values(), key=prioridad)

    # --- D. Proponer un programa de luces (solo lo hace el coordinador) ---
    def proponer_programa(self, eje_prioritario, paso, cruce_ocupado):
        """Calcula el siguiente programa a partir del actual (máquina de fases).

        Fases: espera (todo amarillo) -> todo_rojo -> verde -> amarillo -> todo_rojo -> ...
        """
        p = dict(self.programa)
        tiempo = paso - p["inicio"]

        def cambiar(fase, eje, siguiente=None):
            return {"fase": fase, "eje": eje, "siguiente": siguiente, "inicio": paso}

        if p["fase"] == "espera":
            if eje_prioritario:                       # llegó alguien: despejar y dar verde
                return cambiar("todo_rojo", None, eje_prioritario)
            return p

        if p["fase"] == "verde":
            if eje_prioritario is None and not cruce_ocupado:
                return cambiar("amarillo", p["eje"], None)          # ya no hay nadie
            if eje_prioritario and eje_prioritario != p["eje"] and tiempo >= VERDE_MINIMO:
                return cambiar("amarillo", p["eje"], eje_prioritario)  # le toca al otro eje
            return p

        if p["fase"] == "amarillo":
            if tiempo >= DURACION_AMARILLO:
                return cambiar("todo_rojo", None, p["siguiente"])
            return p

        if p["fase"] == "todo_rojo":
            if tiempo < DURACION_TODO_ROJO or cruce_ocupado:
                return p                                  # esperar a que se vacíe el cruce
            siguiente = p["siguiente"] or eje_prioritario
            if siguiente:
                return cambiar("verde", siguiente)
            return cambiar("espera", None)
        return p

    # --- D/E. Validar la propuesta (lo hacen los participantes) ---
    def validar_propuesta(self, propuesta, cruce_ocupado):
        """Regresa (True, "ok") si la propuesta es segura; si no, (False, motivo)."""
        colores = colores_del_programa(propuesta)
        verdes = {EJE_DE[a] for a, c in colores.items() if c == "verde"}
        if len(verdes) > 1:
            return False, "verde en los dos ejes"
        actual = self.programa
        if propuesta["fase"] == "verde":
            if actual["fase"] == "verde" and actual["eje"] != propuesta["eje"]:
                return False, "cambio de eje sin amarillo ni todo rojo"
            if actual["fase"] != "verde" and cruce_ocupado:
                return False, "el cruce no está despejado"
        return True, "ok"

    def aplicar_programa(self, programa):
        """Guarda el programa confirmado y pone el color de este semáforo."""
        self.programa = dict(programa)
        color = colores_del_programa(programa)[self.acceso]
        if hasattr(self, "cambiar_color"):
            self.cambiar_color(color)    # método del semáforo de Ángel, si existe
        else:
            self.color = color


def ciclo_de_coordinacion(semaforos, paso, cruce_ocupado=False, vehiculos_activos=None):
    """Un ciclo del protocolo entre los 4 semáforos. Regresa un registro del ciclo.

    semaforos: lista con los 4 semáforos (cada uno con RolCoordinador).
    cruce_ocupado: True si hay un vehículo dentro del área de cruce.
    vehiculos_activos: ids de vehículos que siguen en la simulación (para purgar).
    """
    # 1. Cada semáforo purga sus datos viejos y cuenta la espera de los que siguen.
    for s in semaforos:
        s.purgar(paso, vehiculos_activos)
        s.contar_espera()

    # 2. Intercambio: cada semáforo comparte su mejor solicitud.
    candidatos = [(s.mejor_solicitud(paso), s) for s in semaforos]
    candidatos = [(sol, s) for sol, s in candidatos if sol is not None]

    # 3. C. Elegir coordinador: todos calculan lo mismo, así que solo hay uno.
    if candidatos:
        mejor, coordinador = min(candidatos, key=lambda c: prioridad(c[0]))
        eje_prioritario = EJE_DE[mejor.acceso]
    else:
        # Sin solicitudes: el primero en el orden fijo cuida el regreso a amarillo.
        mejor = None
        coordinador = min(semaforos, key=lambda s: ORDEN_ACCESOS.index(s.acceso))
        eje_prioritario = None
    for s in semaforos:
        s.es_coordinador = s is coordinador

    # 4. D. El coordinador propone; E. los participantes revisan.
    propuesta = coordinador.proponer_programa(eje_prioritario, paso, cruce_ocupado)
    respuestas = {s.acceso: s.validar_propuesta(propuesta, cruce_ocupado)
                  for s in semaforos if s is not coordinador}
    aceptada = all(ok for ok, _ in respuestas.values())

    # 5. Si todos confirman se aplica; si alguien rechaza, se queda el programa seguro actual.
    programa = propuesta if aceptada else coordinador.programa
    for s in semaforos:
        s.aplicar_programa(programa)

    return {
        "paso": paso,
        "coordinador": coordinador.acceso,
        "vehiculo_prioritario": mejor.vehiculo_id if mejor else None,
        "eje_prioritario": eje_prioritario,
        "propuesta_aceptada": aceptada,
        "rechazos": {a: m for a, (ok, m) in respuestas.items() if not ok},
        "programa": dict(programa),
    }


# --- G. Datos para Unity ---
def estado_para_unity(semaforos, paso):
    """Diccionario listo para convertir a JSON (json.dumps) y mandarlo a Unity."""
    coordinador = next((s.acceso for s in semaforos if s.es_coordinador), None)
    programa = semaforos[0].programa
    return {
        "paso": paso,
        "coordinador": coordinador,
        "eje_verde": programa["eje"] if programa["fase"] == "verde" else None,
        "fase": programa["fase"],
        "semaforos": [
            {"id": s.acceso, "color": colores_del_programa(programa)[s.acceso],
             "solicitudes": len(s.solicitudes), "es_coordinador": s.es_coordinador}
            for s in semaforos
        ],
    }


if __name__ == "__main__":
    # Pequeña demostración sin Mesa: python3 coordinacion.py
    import json

    class SemaforoDemo(RolCoordinador):
        def __init__(self, acceso):
            self.iniciar_coordinacion(acceso)

    semaforos = [SemaforoDemo(a) for a in ORDEN_ACCESOS]
    por_acceso = {s.acceso: s for s in semaforos}

    for paso in range(1, 21):
        # Un coche en el norte acercándose (ETA baja 1 por paso) hasta que cruza en el paso 8.
        if paso <= 7:
            por_acceso["N"].recibir_solicitud("auto1", 8 - paso, paso)
        elif paso == 8:
            por_acceso["N"].retirar_solicitud("auto1", paso)
        # Un coche en el este desde el paso 3; espera su verde y cruza en el paso 12.
        if 3 <= paso <= 11:
            por_acceso["E"].recibir_solicitud("auto2", max(0, 6 - paso), paso)
        elif paso == 12:
            por_acceso["E"].retirar_solicitud("auto2", paso)
        # El auto3 manda una sola solicitud y desaparece (se debe purgar).
        if paso == 2:
            por_acceso["S"].recibir_solicitud("auto3", 4, paso)

        ciclo_de_coordinacion(semaforos, paso)
        estado = estado_para_unity(semaforos, paso)
        colores = " ".join(f"{s['id']}={s['color']:<8}" for s in estado["semaforos"])
        print(f"paso {paso:2}  coordinador={estado['coordinador']}  fase={estado['fase']:<9} {colores}")

    print("\nSolicitudes purgadas:", [p for s in semaforos for p in s.purgadas])
    print("\nEjemplo de JSON para Unity:")
    print(json.dumps(estado_para_unity(semaforos, 20), ensure_ascii=False))
