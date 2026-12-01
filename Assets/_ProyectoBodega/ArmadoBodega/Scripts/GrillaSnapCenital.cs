using System.Collections.Generic;
using UnityEngine;

namespace ProyectoBodega.ArmadoBodega
{
    /// <summary>
    /// Proyección ortográfica cenital por plano matemático (sin raycast físico)
    /// y lógica de snap sobre macro-grilla 15 m / sub-grilla 7.5 m respetando zonas intocables.
    /// </summary>
    public class GrillaSnapCenital : MonoBehaviour
    {
        [Header("Cámara y Tolerancia")]
        [SerializeField] private Camera camaraCenital;
        [SerializeField] private float radioSnapMetros = 4.5f;

        [Header("Geometría Base 1:1 de Bodega")]
        [SerializeField] private float origenX = -59.984f;
        [SerializeField] private float origenZ = -62.5014f;
        [SerializeField] private float anchoNave = 120.0f;
        [SerializeField] private float fondoNave = 60.0f;
        [SerializeField] private float pasoMacroGrilla = 15.0f;
        [SerializeField] private float pasoSubGrilla = 7.5f;

        [Header("Exclusiones y Zonas Intocables")]
        [SerializeField] private float[] columnasExcluidasX = { -30.20f, -15.19f, 52.07f };
        [SerializeField] private ZonaIntocableRect[] zonasIntocables =
        {
            new ZonaIntocableRect("Zona_Intocable_ASRS_Norte_Sur", -38.79f, 11.39f, -61.50f, -4.25f),
            new ZonaIntocableRect("Zona_Intocable_Carga_Inductiva", 25.90f, 42.10f, -59.50f, -52.70f),
            new ZonaIntocableRect("Zona_Intocable_Mantenimiento", -57.11f, -49.51f, -42.00f, -39.00f),
            new ZonaIntocableRect("Zona_Intocable_Muelles_Trailers", 15.19f, 53.50f, -22.56f, 13.50f)
        };

        public float OrigenX => origenX;
        public float OrigenZ => origenZ;
        public float AnchoNave => anchoNave;
        public float FondoNave => fondoNave;
        public float RadioSnapMetros => radioSnapMetros;

        private void Awake()
        {
            ResolverCamara();
        }

        private Camera ResolverCamara()
        {
            if (camaraCenital == null)
            {
                camaraCenital = Camera.main;
            }
            return camaraCenital;
        }

        public bool ProyectarPunteroEnPlano(Vector2 screenPos, float alturaPlanoY, out Vector3 puntoMundo)
        {
            Camera cam = ResolverCamara();
            if (cam == null)
            {
                puntoMundo = Vector3.zero;
                return false;
            }

            Ray ray = cam.ScreenPointToRay(screenPos);
            Plane planoObjetivo = new Plane(Vector3.up, new Vector3(0f, alturaPlanoY, 0f));
            if (planoObjetivo.Raycast(ray, out float distancia))
            {
                puntoMundo = ray.GetPoint(distancia);
                puntoMundo.y = alturaPlanoY;
                return true;
            }

            puntoMundo = Vector3.zero;
            return false;
        }

        public bool EstaEnZonaIntocable(Vector3 puntoMundo, out string nombreZona)
        {
            if (zonasIntocables != null)
            {
                for (int i = 0; i < zonasIntocables.Length; i++)
                {
                    if (zonasIntocables[i].Contiene(puntoMundo))
                    {
                        nombreZona = zonasIntocables[i].nombreZona;
                        return true;
                    }
                }
            }

            nombreZona = string.Empty;
            return false;
        }

        public bool EsColumnaExcluida(float x)
        {
            if (columnasExcluidasX == null) return false;
            for (int i = 0; i < columnasExcluidasX.Length; i++)
            {
                if (Mathf.Abs(x - columnasExcluidasX[i]) <= 0.5f)
                {
                    return true;
                }
            }
            return false;
        }

        public Vector3 AjustarAGrillaLibre(Vector3 puntoMundo, TipoPiezaArmado tipoPieza, float alturaY)
        {
            float paso = tipoPieza == TipoPiezaArmado.ColumnaCentral ? pasoSubGrilla : pasoMacroGrilla;
            float snappedX = origenX + Mathf.Round((puntoMundo.x - origenX) / paso) * paso;
            float snappedZ = origenZ + Mathf.Round((puntoMundo.z - origenZ) / paso) * paso;

            if (tipoPieza == TipoPiezaArmado.ColumnaCentral)
            {
                snappedZ = -32.877f;
            }
            else if (tipoPieza == TipoPiezaArmado.CubiertaNave)
            {
                snappedZ = origenZ + fondoNave * 0.5f;
            }

            return new Vector3(snappedX, alturaY, snappedZ);
        }

        public DefinicionSlotArmado BuscarSlotValidoMasCercano(
            Vector3 puntoMundo,
            IReadOnlyList<DefinicionSlotArmado> slotsPasoActivo,
            out float distancia)
        {
            DefinicionSlotArmado mejor = null;
            float mejorDistancia = float.MaxValue;

            if (slotsPasoActivo == null)
            {
                distancia = float.MaxValue;
                return null;
            }

            for (int i = 0; i < slotsPasoActivo.Count; i++)
            {
                DefinicionSlotArmado slot = slotsPasoActivo[i];
                if (slot == null || slot.ocupado) continue;

                if (slot.tipoPieza == TipoPiezaArmado.ColumnaCentral && EsColumnaExcluida(slot.posicionSnapMundo.x))
                {
                    continue;
                }

                float d;
                if (slot.esPanelCubiertaLargo)
                {
                    float dx = Mathf.Abs(puntoMundo.x - slot.posicionSnapMundo.x);
                    bool dentroRangoZ = puntoMundo.z >= (origenZ - 2.0f) && puntoMundo.z <= (origenZ + fondoNave + 2.0f);
                    if (!dentroRangoZ || dx > radioSnapMetros) continue;
                    d = dx;
                }
                else
                {
                    float dx = puntoMundo.x - slot.posicionSnapMundo.x;
                    float dz = puntoMundo.z - slot.posicionSnapMundo.z;
                    d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d > radioSnapMetros) continue;
                }

                if (d < mejorDistancia)
                {
                    mejorDistancia = d;
                    mejor = slot;
                }
            }

            distancia = mejor != null ? mejorDistancia : float.MaxValue;
            return mejor;
        }
    }
}
