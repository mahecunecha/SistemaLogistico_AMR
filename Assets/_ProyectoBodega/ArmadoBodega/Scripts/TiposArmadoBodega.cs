using System;
using UnityEngine;

namespace ProyectoBodega.ArmadoBodega
{
    public enum TipoPiezaArmado
    {
        ColumnaCentral = 0,
        MuroPerimetral = 1,
        PortonIndustrial = 2,
        MuroMuelleNorte = 3,
        CubiertaNave = 4
    }

    [Serializable]
    public class DefinicionSlotArmado
    {
        public string idSlot;
        public int pasoIndice;
        public TipoPiezaArmado tipoPieza;
        public string etiquetaCota;
        public Vector3 posicionSnapMundo;
        public Vector3 rotacionEulerSnap;
        public float alturaPlanoY;
        public Vector2 tamanoGuiaXZ;
        public bool esPanelCubiertaLargo;
        public bool ocupado;

        [NonSerialized] public GameObject instanciaColocada;
        [NonSerialized] public GameObject slotVisualGuia;
    }

    [Serializable]
    public struct MetadatosPasoArmado
    {
        public int pasoIndice;
        public TipoPiezaArmado tipoPieza;
        public string tituloPaso;
        public string instruccion;
        public string nombrePieza;
        public string medidasPieza;
        public string resumenGrilla;
        public float alturaPlanoY;
    }

    [Serializable]
    public struct DatosCategoriaInventario
    {
        public TipoPiezaArmado tipoPieza;
        public string nombreCategoria;
        public string medidasReferencia;
        public int totalRequerido;
        public int restantes;
        public bool completada;
    }

    [Serializable]
    public struct ZonaIntocableRect
    {
        public string nombreZona;
        public float minX;
        public float maxX;
        public float minZ;
        public float maxZ;

        public ZonaIntocableRect(string nombre, float minX, float maxX, float minZ, float maxZ)
        {
            nombreZona = nombre;
            this.minX = minX;
            this.maxX = maxX;
            this.minZ = minZ;
            this.maxZ = maxZ;
        }

        public bool Contiene(Vector3 puntoMundo)
        {
            return puntoMundo.x >= minX && puntoMundo.x <= maxX &&
                   puntoMundo.z >= minZ && puntoMundo.z <= maxZ;
        }
    }
}
