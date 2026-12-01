using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ProyectoBodega.ArmadoBodega
{
    /// <summary>
    /// Orquestador de los 5 pasos secuenciales de armado tipo plano arquitectónico
    /// con drag & drop en grilla, guías enmarcadas, ghost cenital y confirmación visual al colocar.
    /// </summary>
    public class GestorGuiaArmado : MonoBehaviour
    {
        [Header("Dependencias de Escena")]
        [SerializeField] private GrillaSnapCenital grillaSnap;
        [SerializeField] private UIManualArmado uiManual;
        [SerializeField] private Transform contenedorPiezasColocadas;
        [SerializeField] private Transform contenedorGuiasPaso;

        [Header("Prefabs Wrapper Normalizados")]
        [SerializeField] private GameObject prefabColumnaCentral;
        [SerializeField] private GameObject prefabMuroPerimetral;
        [SerializeField] private GameObject prefabPortonIndustrial;
        [SerializeField] private GameObject prefabMuroMuelleNorte;
        [SerializeField] private GameObject prefabCubiertaNave;

        [Header("Materiales de Feedback")]
        [SerializeField] private Material matSlotGuiaNeutro;
        [SerializeField] private Material matSlotGuiaBorde;
        [SerializeField] private Material matSlotSnapValido;
        [SerializeField] private Material matSlotBloqueadoError;
        [SerializeField] private Material matGhostBordeValido;
        [SerializeField] private Material matGhostBordeError;
        [SerializeField] private Material matConfirmacionColocacion;
        [SerializeField] private Material matHuellaPiezaFijada;

        [Header("Animación de Confirmación")]
        [SerializeField] private float duracionPulsoConfirmacion = 1.0f;

        [Header("Transición a Turno")]
        [SerializeField] private string nombreEscenaTurno = "Bodega_TurnoNocturno";

        private readonly List<DefinicionSlotArmado> todosLosSlots = new List<DefinicionSlotArmado>(41);
        private readonly List<DefinicionSlotArmado> slotsPasoActivo = new List<DefinicionSlotArmado>(16);
        private readonly Dictionary<int, MetadatosPasoArmado> metadatosPorPaso = new Dictionary<int, MetadatosPasoArmado>(5);

        private int pasoActual = 1;
        private bool armadoCompletado = false;
        private bool arrastrando = false;
        private float rotacionManualY = 0f;
        private GameObject ghostActual;
        private Renderer[] ghostRenderers;
        private DefinicionSlotArmado slotCandidatoActual;

        private void Start()
        {
            if (grillaSnap == null)
            {
                grillaSnap = FindFirstObjectByType<GrillaSnapCenital>();
            }
            if (uiManual == null)
            {
                uiManual = FindFirstObjectByType<UIManualArmado>();
            }

            InicializarMetadatosYPiezas();
            ActivarPaso(1);
        }

        private void Update()
        {
            AnimarPulsoGuiasPendientes();

            if (!arrastrando || armadoCompletado) return;

            if (Input.GetKeyDown(KeyCode.R))
            {
                rotacionManualY = Mathf.Repeat(rotacionManualY + 90f, 360f);
            }

            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
            {
                CancelarArrastre("Arrastre cancelado.");
                return;
            }

            ActualizarArrastre(Input.mousePosition);

            if (Input.GetMouseButtonUp(0))
            {
                FinalizarArrastre(Input.mousePosition);
            }
        }

        public bool IniciarArrastreCategoria(TipoPiezaArmado categoriaElegida, Vector2 screenPos)
        {
            if (armadoCompletado)
            {
                if (uiManual != null)
                {
                    uiManual.ActualizarEstadoFeedback("El armado estructural ya está completo.", true, false);
                }
                return false;
            }

            if (arrastrando) return false;

            int restantesCat = ContarRestantesPorTipo(categoriaElegida);
            if (restantesCat <= 0)
            {
                if (uiManual != null)
                {
                    uiManual.ActualizarEstadoFeedback("Esa categoría ya completó todas sus piezas en el plano.", false, true);
                }
                return false;
            }

            if (!metadatosPorPaso.TryGetValue(pasoActual, out MetadatosPasoArmado meta) || categoriaElegida != meta.tipoPieza)
            {
                if (uiManual != null)
                {
                    uiManual.ActualizarEstadoFeedback(
                        "Esa categoría no corresponde a la misión actual. Revisa el inventario y el objetivo del paso.",
                        false,
                        true);
                }
                return false;
            }

            GameObject prefab = ObtenerPrefabPorTipo(meta.tipoPieza);
            if (prefab == null)
            {
                if (uiManual != null)
                {
                    uiManual.ActualizarEstadoFeedback($"ERROR: Falta prefab para {meta.nombrePieza}.", false, true);
                }
                return false;
            }

            arrastrando = true;
            rotacionManualY = slotsPasoActivo.Count > 0 ? slotsPasoActivo[0].rotacionEulerSnap.y : 0f;
            slotCandidatoActual = null;

            ghostActual = Instantiate(prefab);
            ghostActual.name = $"Ghost_{meta.tipoPieza}";
            EliminarColliders(ghostActual);
            AgregarSiluetaGhostCenital(ghostActual, meta.tipoPieza);

            ghostRenderers = ghostActual.GetComponentsInChildren<Renderer>(true);
            AplicarEstadoVisualGhost(false);

            ActualizarArrastre(screenPos);
            return true;
        }

        public void ActualizarArrastre(Vector2 screenPos)
        {
            if (!arrastrando || ghostActual == null || grillaSnap == null) return;
            if (!metadatosPorPaso.TryGetValue(pasoActual, out MetadatosPasoArmado meta)) return;

            if (!grillaSnap.ProyectarPunteroEnPlano(screenPos, meta.alturaPlanoY, out Vector3 puntoMundo))
            {
                return;
            }

            slotCandidatoActual = grillaSnap.BuscarSlotValidoMasCercano(puntoMundo, slotsPasoActivo, out _);

            if (slotCandidatoActual != null)
            {
                ghostActual.transform.position = slotCandidatoActual.posicionSnapMundo;
                ghostActual.transform.rotation = Quaternion.Euler(slotCandidatoActual.rotacionEulerSnap);
                AplicarEstadoVisualGhost(true);
                ResaltarGuiaCandidata(slotCandidatoActual);
                if (uiManual != null)
                {
                    uiManual.ActualizarEstadoFeedback(
                        $"POSICIÓN VÁLIDA: {slotCandidatoActual.idSlot} ({slotCandidatoActual.etiquetaCota})",
                        true,
                        false);
                }
            }
            else
            {
                ghostActual.transform.position = new Vector3(puntoMundo.x, meta.alturaPlanoY, puntoMundo.z);
                ghostActual.transform.rotation = Quaternion.Euler(0f, rotacionManualY, 0f);
                AplicarEstadoVisualGhost(false);
                ResaltarGuiaCandidata(null);

                if (uiManual != null)
                {
                    if (grillaSnap.EstaEnZonaIntocable(puntoMundo, out string nombreZona))
                    {
                        uiManual.ActualizarEstadoFeedback(
                            $"ZONA RESTRINGIDA: {nombreZona}",
                            false,
                            true);
                    }
                    else
                    {
                        uiManual.ActualizarEstadoFeedback(
                            "FUERA DE POSICIÓN: Ubica el elemento sobre una guía cian activa.",
                            false,
                            true);
                    }
                }
            }
        }

        public void FinalizarArrastre(Vector2 screenPos)
        {
            if (!arrastrando) return;

            bool sobreUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (!sobreUI)
            {
                ActualizarArrastre(screenPos);
            }

            DefinicionSlotArmado slotObjetivo = sobreUI ? null : slotCandidatoActual;

            DestruirGhost();
            arrastrando = false;
            slotCandidatoActual = null;
            ResaltarGuiaCandidata(null);

            if (sobreUI)
            {
                if (uiManual != null)
                {
                    uiManual.ActualizarEstadoFeedback("Arrastre cancelado sobre el panel de inventario.", false, false);
                }
                return;
            }

            if (slotObjetivo == null || slotObjetivo.ocupado)
            {
                if (uiManual != null)
                {
                    uiManual.ActualizarEstadoFeedback("Posición no válida. Coloca el elemento sobre una guía cian de la misión actual.", false, true);
                }
                return;
            }

            ColocarPiezaEnSlot(slotObjetivo);
        }

        public void PasarAInicioDeTurno()
        {
            if (!armadoCompletado)
            {
                if (uiManual != null)
                {
                    uiManual.ActualizarEstadoFeedback("Completa los 5 pasos antes de iniciar el turno.", false, true);
                }
                return;
            }

            if (string.IsNullOrEmpty(nombreEscenaTurno))
            {
                if (uiManual != null)
                {
                    uiManual.ActualizarEstadoFeedback("ERROR: Escena de destino no configurada.", false, true);
                }
                return;
            }

            SceneManager.LoadScene(nombreEscenaTurno, LoadSceneMode.Single);
        }

        private void CancelarArrastre(string motivo)
        {
            DestruirGhost();
            arrastrando = false;
            slotCandidatoActual = null;
            ResaltarGuiaCandidata(null);
            if (uiManual != null)
            {
                uiManual.ActualizarEstadoFeedback(motivo, false, false);
            }
        }

        private void ColocarPiezaEnSlot(DefinicionSlotArmado slot)
        {
            GameObject prefab = ObtenerPrefabPorTipo(slot.tipoPieza);
            if (prefab == null) return;

            GameObject instancia = Instantiate(
                prefab,
                slot.posicionSnapMundo,
                Quaternion.Euler(slot.rotacionEulerSnap),
                contenedorPiezasColocadas);
            instancia.name = $"{slot.idSlot}_{slot.tipoPieza}";
            EliminarColliders(instancia);
            AgregarRematePlanoCenital(instancia, slot.tipoPieza);

            slot.ocupado = true;
            slot.instanciaColocada = instancia;
            if (slot.slotVisualGuia != null)
            {
                Destroy(slot.slotVisualGuia);
                slot.slotVisualGuia = null;
            }

            StartCoroutine(AnimarConfirmacionPieza(instancia, slot));

            int completadas = ContarCompletadasEnPasoActivo();
            int totalPaso = slotsPasoActivo.Count;

            if (completadas >= totalPaso)
            {
                if (pasoActual < 5)
                {
                    ActivarPaso(pasoActual + 1);
                }
                else
                {
                    CompletarArmadoTotal();
                }
            }
            else if (metadatosPorPaso.TryGetValue(pasoActual, out MetadatosPasoArmado meta))
            {
                if (uiManual != null)
                {
                    uiManual.ActualizarVistaPaso(meta, completadas, totalPaso);
                    uiManual.ActualizarEstadoFeedback(
                        $"FIJADA: {slot.idSlot} ({completadas}/{totalPaso}). Continúa con la siguiente guía.",
                        true,
                        false);
                }
                NotificarInventarioUI();
            }
        }

        private void ActivarPaso(int nuevoPaso)
        {
            pasoActual = nuevoPaso;
            LimpiarGuiasVisuales();
            slotsPasoActivo.Clear();

            for (int i = 0; i < todosLosSlots.Count; i++)
            {
                DefinicionSlotArmado s = todosLosSlots[i];
                if (s.pasoIndice == pasoActual)
                {
                    slotsPasoActivo.Add(s);
                    if (!s.ocupado)
                    {
                        s.slotVisualGuia = CrearGuiaVisual(s);
                    }
                }
            }

            if (metadatosPorPaso.TryGetValue(pasoActual, out MetadatosPasoArmado meta))
            {
                if (uiManual != null)
                {
                    uiManual.ActualizarVistaPaso(meta, ContarCompletadasEnPasoActivo(), slotsPasoActivo.Count);
                }
            }

            NotificarInventarioUI();
        }

        private void CompletarArmadoTotal()
        {
            armadoCompletado = true;
            LimpiarGuiasVisuales();
            NotificarInventarioUI();
            if (uiManual != null)
            {
                uiManual.MostrarEstadoCompletado(todosLosSlots.Count);
            }
        }

        private void NotificarInventarioUI()
        {
            if (uiManual == null) return;

            TipoPiezaArmado[] orden =
            {
                TipoPiezaArmado.ColumnaCentral,
                TipoPiezaArmado.MuroPerimetral,
                TipoPiezaArmado.PortonIndustrial,
                TipoPiezaArmado.MuroMuelleNorte,
                TipoPiezaArmado.CubiertaNave
            };

            DatosCategoriaInventario[] datos = new DatosCategoriaInventario[orden.Length];
            for (int i = 0; i < orden.Length; i++)
            {
                TipoPiezaArmado tipo = orden[i];
                ContarPiezasPorTipo(tipo, out int total, out int restantes);
                ObtenerEtiquetaCategoria(tipo, out string nombreCat, out string medidasRef);

                datos[i] = new DatosCategoriaInventario
                {
                    tipoPieza = tipo,
                    nombreCategoria = nombreCat,
                    medidasReferencia = medidasRef,
                    totalRequerido = total,
                    restantes = restantes,
                    completada = total > 0 && restantes == 0
                };
            }

            uiManual.ActualizarInventarioCategorias(datos);
        }

        private void ObtenerEtiquetaCategoria(TipoPiezaArmado tipo, out string nombre, out string medidas)
        {
            foreach (KeyValuePair<int, MetadatosPasoArmado> kvp in metadatosPorPaso)
            {
                if (kvp.Value.tipoPieza == tipo)
                {
                    nombre = kvp.Value.nombrePieza;
                    medidas = kvp.Value.medidasPieza;
                    return;
                }
            }

            nombre = tipo.ToString();
            medidas = string.Empty;
        }

        private int ContarRestantesPorTipo(TipoPiezaArmado tipo)
        {
            ContarPiezasPorTipo(tipo, out _, out int restantes);
            return restantes;
        }

        private void ContarPiezasPorTipo(TipoPiezaArmado tipo, out int total, out int restantes)
        {
            total = 0;
            restantes = 0;
            for (int i = 0; i < todosLosSlots.Count; i++)
            {
                DefinicionSlotArmado s = todosLosSlots[i];
                if (s != null && s.tipoPieza == tipo)
                {
                    total++;
                    if (!s.ocupado)
                    {
                        restantes++;
                    }
                }
            }
        }

        private int ContarCompletadasEnPasoActivo()
        {
            int count = 0;
            for (int i = 0; i < slotsPasoActivo.Count; i++)
            {
                if (slotsPasoActivo[i].ocupado) count++;
            }
            return count;
        }

        private Material ObtenerMaterialBordeGuia()
        {
            return matSlotGuiaBorde != null ? matSlotGuiaBorde : matSlotGuiaNeutro;
        }

        private Material ObtenerMaterialConfirmacion()
        {
            return matConfirmacionColocacion != null ? matConfirmacionColocacion : matSlotSnapValido;
        }

        private GameObject CrearGuiaVisual(DefinicionSlotArmado slot)
        {
            GameObject root = new GameObject($"Guia_{slot.idSlot}");
            if (contenedorGuiasPaso != null)
            {
                root.transform.SetParent(contenedorGuiasPaso, false);
            }

            int ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");
            if (ignoreLayer >= 0)
            {
                root.layer = ignoreLayer;
            }

            float yGuia = slot.pasoIndice == 5 ? 15.360f : 0.240f;
            root.transform.position = new Vector3(slot.posicionSnapMundo.x, yGuia, slot.posicionSnapMundo.z);
            root.transform.rotation = Quaternion.Euler(0f, slot.rotacionEulerSnap.y, 0f);

            float ancho = slot.tamanoGuiaXZ.x;
            float fondo = slot.tamanoGuiaXZ.y;
            float grosorBorde = slot.pasoIndice == 5 ? 0.45f : 0.32f;
            Material matBorde = ObtenerMaterialBordeGuia();

            CrearQuadLocal("Fondo_Slot", root.transform, Vector3.zero, new Vector2(ancho, fondo), matSlotGuiaNeutro, ignoreLayer);
            CrearMarcoBordes(root.transform, ancho, fondo, grosorBorde, 0.02f, matBorde, ignoreLayer);

            Vector2 tamanoNucleo = slot.pasoIndice == 1
                ? new Vector2(0.95f, 0.95f)
                : new Vector2(Mathf.Min(1.6f, ancho * 0.25f), Mathf.Min(0.55f, fondo * 0.35f));
            CrearQuadLocal("Nucleo_Centro", root.transform, new Vector3(0f, 0.03f, 0f), tamanoNucleo, matBorde, ignoreLayer);

            return root;
        }

        private static void CrearMarcoBordes(
            Transform parent,
            float ancho,
            float fondo,
            float grosor,
            float offsetY,
            Material material,
            int layer)
        {
            float halfX = Mathf.Max(0.1f, (ancho - grosor) * 0.5f);
            float halfZ = Mathf.Max(0.1f, (fondo - grosor) * 0.5f);
            float innerZ = Mathf.Max(0.1f, fondo - grosor * 2f);

            CrearQuadLocal("Borde_N", parent, new Vector3(0f, offsetY, halfZ), new Vector2(ancho, grosor), material, layer);
            CrearQuadLocal("Borde_S", parent, new Vector3(0f, offsetY, -halfZ), new Vector2(ancho, grosor), material, layer);
            CrearQuadLocal("Borde_E", parent, new Vector3(halfX, offsetY, 0f), new Vector2(grosor, innerZ), material, layer);
            CrearQuadLocal("Borde_O", parent, new Vector3(-halfX, offsetY, 0f), new Vector2(grosor, innerZ), material, layer);
        }

        private static GameObject CrearQuadLocal(
            string name,
            Transform parent,
            Vector3 localPos,
            Vector2 sizeXZ,
            Material material,
            int layer)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = localPos;
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(sizeXZ.x, sizeXZ.y, 1f);
            if (layer >= 0)
            {
                quad.layer = layer;
            }

            Collider col = quad.GetComponent<Collider>();
            if (col != null)
            {
                Destroy(col);
            }

            MeshRenderer mr = quad.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = material;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            return quad;
        }

        private void AnimarPulsoGuiasPendientes()
        {
            float pulso = 1.0f + 0.035f * Mathf.Sin(Time.unscaledTime * 4.0f);
            for (int i = 0; i < slotsPasoActivo.Count; i++)
            {
                DefinicionSlotArmado s = slotsPasoActivo[i];
                if (s == null || s.ocupado || s.slotVisualGuia == null) continue;

                float escala = (arrastrando && s == slotCandidatoActual) ? 1.04f : pulso;
                s.slotVisualGuia.transform.localScale = new Vector3(escala, 1f, escala);
            }
        }

        private void AgregarSiluetaGhostCenital(GameObject ghost, TipoPiezaArmado tipo)
        {
            int ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");
            Vector2 tamano;
            float ySuperior;
            float grosorBorde = 0.38f;

            switch (tipo)
            {
                case TipoPiezaArmado.ColumnaCentral:
                    tamano = new Vector2(3.4f, 3.4f);
                    ySuperior = 10.12f;
                    CrearQuadLocal("Huella_Ghost_Base", ghost.transform, new Vector3(0f, 0.32f, 0f), new Vector2(3.0f, 3.0f), matSlotBloqueadoError, ignoreLayer);
                    break;
                case TipoPiezaArmado.MuroPerimetral:
                case TipoPiezaArmado.MuroMuelleNorte:
                    tamano = new Vector2(15.0f, 2.4f);
                    ySuperior = 15.26f;
                    break;
                case TipoPiezaArmado.PortonIndustrial:
                    tamano = new Vector2(15.0f, 4.6f);
                    ySuperior = 15.26f;
                    break;
                case TipoPiezaArmado.CubiertaNave:
                    tamano = new Vector2(15.0f, 60.0f);
                    ySuperior = 5.75f;
                    grosorBorde = 0.55f;
                    break;
                default:
                    tamano = new Vector2(4.0f, 4.0f);
                    ySuperior = 0.35f;
                    break;
            }

            CrearQuadLocal("Huella_Ghost_Cenital", ghost.transform, new Vector3(0f, ySuperior, 0f), tamano, matSlotBloqueadoError, ignoreLayer);
            CrearMarcoBordes(ghost.transform, tamano.x, tamano.y, grosorBorde, ySuperior + 0.04f, matSlotBloqueadoError, ignoreLayer);
        }

        private void AplicarEstadoVisualGhost(bool esValido)
        {
            if (ghostRenderers == null) return;

            Material matRelleno = esValido ? matSlotSnapValido : matSlotBloqueadoError;
            Material matBorde = esValido
                ? (matGhostBordeValido != null ? matGhostBordeValido : matSlotSnapValido)
                : (matGhostBordeError != null ? matGhostBordeError : matSlotBloqueadoError);

            for (int i = 0; i < ghostRenderers.Length; i++)
            {
                Renderer r = ghostRenderers[i];
                if (r == null) continue;

                bool esBorde = r.gameObject.name.StartsWith("Borde_");
                Material matObjetivo = esBorde ? matBorde : matRelleno;
                if (matObjetivo == null) continue;

                int len = r.sharedMaterials.Length;
                if (len <= 1)
                {
                    r.sharedMaterial = matObjetivo;
                }
                else
                {
                    Material[] mats = new Material[len];
                    for (int m = 0; m < len; m++) mats[m] = matObjetivo;
                    r.sharedMaterials = mats;
                }
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        private void AgregarRematePlanoCenital(GameObject instancia, TipoPiezaArmado tipo)
        {
            if (matHuellaPiezaFijada == null) return;

            int ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");
            if (tipo == TipoPiezaArmado.ColumnaCentral)
            {
                CrearQuadLocal("Remate_Plano_Cenital", instancia.transform, new Vector3(0f, 10.05f, 0f), new Vector2(2.1f, 2.1f), matHuellaPiezaFijada, ignoreLayer);
            }
            else if (tipo == TipoPiezaArmado.MuroPerimetral ||
                     tipo == TipoPiezaArmado.PortonIndustrial ||
                     tipo == TipoPiezaArmado.MuroMuelleNorte)
            {
                CrearQuadLocal("Remate_Plano_Cenital", instancia.transform, new Vector3(0f, 15.22f, 0f), new Vector2(15.0f, 0.85f), matHuellaPiezaFijada, ignoreLayer);
            }
        }

        private IEnumerator AnimarConfirmacionPieza(GameObject instancia, DefinicionSlotArmado slot)
        {
            if (instancia == null) yield break;

            float duracion = Mathf.Max(0.2f, duracionPulsoConfirmacion);
            Renderer[] renderers = instancia.GetComponentsInChildren<Renderer>(true);
            Material[][] materialesOriginales = new Material[renderers.Length][];
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    materialesOriginales[i] = renderers[i].sharedMaterials;
                }
            }

            Material matConfirmacion = ObtenerMaterialConfirmacion();
            int ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");
            GameObject halo = new GameObject($"Halo_Confirmacion_{slot.idSlot}");
            if (contenedorPiezasColocadas != null)
            {
                halo.transform.SetParent(contenedorPiezasColocadas, false);
            }
            float yHalo = slot.pasoIndice == 5 ? 15.42f : 0.30f;
            halo.transform.position = new Vector3(slot.posicionSnapMundo.x, yHalo, slot.posicionSnapMundo.z);
            halo.transform.rotation = Quaternion.Euler(0f, slot.rotacionEulerSnap.y, 0f);
            float grosorHalo = slot.pasoIndice == 5 ? 0.55f : 0.42f;
            CrearMarcoBordes(halo.transform, slot.tamanoGuiaXZ.x, slot.tamanoGuiaXZ.y, grosorHalo, 0f, matConfirmacion, ignoreLayer);

            bool pulsoActivo = false;
            bool materialesRestaurados = false;
            float transcurrido = 0f;

            while (transcurrido < duracion)
            {
                transcurrido += Time.unscaledDeltaTime;
                float norm = Mathf.Clamp01(transcurrido / duracion);

                if (halo != null)
                {
                    float escala = Mathf.Lerp(1.0f, 1.32f, norm);
                    halo.transform.localScale = new Vector3(escala, 1f, escala);
                }

                if (instancia != null)
                {
                    bool debeResaltar = (norm < 0.25f) || (norm >= 0.40f && norm < 0.65f);
                    if (norm < 0.65f)
                    {
                        if (debeResaltar && !pulsoActivo)
                        {
                            AplicarMaterialARenderers(renderers, matConfirmacion);
                            pulsoActivo = true;
                        }
                        else if (!debeResaltar && pulsoActivo)
                        {
                            RestaurarMateriales(renderers, materialesOriginales);
                            pulsoActivo = false;
                        }
                    }
                    else if (!materialesRestaurados)
                    {
                        RestaurarMateriales(renderers, materialesOriginales);
                        materialesRestaurados = true;
                    }
                }

                yield return null;
            }

            if (instancia != null && !materialesRestaurados)
            {
                RestaurarMateriales(renderers, materialesOriginales);
            }

            if (halo != null)
            {
                Destroy(halo);
            }
        }

        private static void RestaurarMateriales(Renderer[] renderers, Material[][] originales)
        {
            if (renderers == null || originales == null) return;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && originales[i] != null)
                {
                    renderers[i].sharedMaterials = originales[i];
                }
            }
        }

        private static void EliminarColliders(GameObject rootObj)
        {
            if (rootObj == null) return;
            Collider[] colliders = rootObj.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null)
                {
                    Destroy(colliders[i]);
                }
            }
        }

        private void LimpiarGuiasVisuales()
        {
            for (int i = 0; i < todosLosSlots.Count; i++)
            {
                if (todosLosSlots[i].slotVisualGuia != null)
                {
                    Destroy(todosLosSlots[i].slotVisualGuia);
                    todosLosSlots[i].slotVisualGuia = null;
                }
            }
        }

        private void ResaltarGuiaCandidata(DefinicionSlotArmado candidata)
        {
            Material matBorde = ObtenerMaterialBordeGuia();
            for (int i = 0; i < slotsPasoActivo.Count; i++)
            {
                DefinicionSlotArmado s = slotsPasoActivo[i];
                if (s.slotVisualGuia == null) continue;

                bool esCandidata = (s == candidata && matSlotSnapValido != null);
                MeshRenderer[] mrs = s.slotVisualGuia.GetComponentsInChildren<MeshRenderer>(true);
                for (int j = 0; j < mrs.Length; j++)
                {
                    MeshRenderer mr = mrs[j];
                    if (mr == null) continue;
                    if (esCandidata)
                    {
                        mr.sharedMaterial = matSlotSnapValido;
                    }
                    else
                    {
                        mr.sharedMaterial = mr.gameObject.name == "Fondo_Slot" ? matSlotGuiaNeutro : matBorde;
                    }
                }
            }
        }

        private static void AplicarMaterialARenderers(Renderer[] renderers, Material mat)
        {
            if (renderers == null || mat == null) return;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                int len = r.sharedMaterials.Length;
                if (len <= 1)
                {
                    r.sharedMaterial = mat;
                }
                else
                {
                    Material[] mats = new Material[len];
                    for (int m = 0; m < len; m++) mats[m] = mat;
                    r.sharedMaterials = mats;
                }
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        private void DestruirGhost()
        {
            if (ghostActual != null)
            {
                Destroy(ghostActual);
                ghostActual = null;
            }
            ghostRenderers = null;
        }

        private GameObject ObtenerPrefabPorTipo(TipoPiezaArmado tipo)
        {
            switch (tipo)
            {
                case TipoPiezaArmado.ColumnaCentral: return prefabColumnaCentral;
                case TipoPiezaArmado.MuroPerimetral: return prefabMuroPerimetral;
                case TipoPiezaArmado.PortonIndustrial: return prefabPortonIndustrial;
                case TipoPiezaArmado.MuroMuelleNorte: return prefabMuroMuelleNorte;
                case TipoPiezaArmado.CubiertaNave: return prefabCubiertaNave;
                default: return null;
            }
        }

        private void InicializarMetadatosYPiezas()
        {
            metadatosPorPaso.Clear();
            todosLosSlots.Clear();

            metadatosPorPaso[1] = new MetadatosPasoArmado
            {
                pasoIndice = 1,
                tipoPieza = TipoPiezaArmado.ColumnaCentral,
                tituloPaso = "SOPORTE ESTRUCTURAL DEL EJE CENTRAL",
                instruccion = "Levantar los pilares de soporte a lo largo del eje central de la bodega, respetando los espacios libres de circulación.",
                nombrePieza = "Columnas Centrales",
                medidasPieza = "0.75 x 10.01 x 0.60 m",
                resumenGrilla = "SUB-GRILLA 7.5 m",
                alturaPlanoY = 0.200f
            };

            metadatosPorPaso[2] = new MetadatosPasoArmado
            {
                pasoIndice = 2,
                tipoPieza = TipoPiezaArmado.MuroPerimetral,
                tituloPaso = "CERRAMIENTO DEL PERÍMETRO EXTERIOR",
                instruccion = "Cerrar los tramos exteriores oeste, sur y este de la nave, reservando los vanos de acceso y evitando invadir áreas restringidas.",
                nombrePieza = "Muros Perimetrales",
                medidasPieza = "15.0 x 15.2 x 0.10 m",
                resumenGrilla = "MACRO-GRILLA 15.0 m",
                alturaPlanoY = 0.000f
            };

            metadatosPorPaso[3] = new MetadatosPasoArmado
            {
                pasoIndice = 3,
                tipoPieza = TipoPiezaArmado.PortonIndustrial,
                tituloPaso = "ACCESOS VEHICULARES DE GRAN FORMATO",
                instruccion = "Habilitar los accesos vehiculares industriales en los vanos abiertos de las fachadas sur y este sin invadir zonas operativas.",
                nombrePieza = "Portones Industriales",
                medidasPieza = "15.0 x 15.2 x 4.52 m",
                resumenGrilla = "MACRO-GRILLA 15.0 m",
                alturaPlanoY = 0.000f
            };

            metadatosPorPaso[4] = new MetadatosPasoArmado
            {
                pasoIndice = 4,
                tipoPieza = TipoPiezaArmado.MuroMuelleNorte,
                tituloPaso = "FACHADA NORTE Y ZONA DE MUELLES",
                instruccion = "Completar el cerramiento del frente norte manteniendo despejados los vanos inferiores destinados a bahías de carga y tráileres.",
                nombrePieza = "Muros Norte Muelles",
                medidasPieza = "15.0 x 15.2 m (Vano 5x5.2)",
                resumenGrilla = "MACRO-GRILLA 15.0 m",
                alturaPlanoY = 0.000f
            };

            metadatosPorPaso[5] = new MetadatosPasoArmado
            {
                pasoIndice = 5,
                tipoPieza = TipoPiezaArmado.CubiertaNave,
                tituloPaso = "CIERRE DE CUBIERTA SUPERIOR",
                instruccion = "Instalar la cobertura superior a lo largo de las ocho franjas longitudinales de la nave para completar la envolvente.",
                nombrePieza = "Cubierta de Nave",
                medidasPieza = "15.0 x 5.7 x 60.0 m",
                resumenGrilla = "FRANJAS 15.0 x 60.0 m",
                alturaPlanoY = 15.340f
            };

            // PASO 1: 9 Columnas de espina central en Z = -32.877 (excluye -30.20, -15.19, +52.07)
            float[] columnasX = { -52.540f, -37.785f, -22.787f, -7.789f, -0.289f, 7.211f, 22.211f, 37.211f, 44.711f };
            for (int i = 0; i < columnasX.Length; i++)
            {
                todosLosSlots.Add(new DefinicionSlotArmado
                {
                    idSlot = $"P1_COL_{i + 1:D2}",
                    pasoIndice = 1,
                    tipoPieza = TipoPiezaArmado.ColumnaCentral,
                    etiquetaCota = $"X={columnasX[i]:0.00} m, Z=-32.88 m",
                    posicionSnapMundo = new Vector3(columnasX[i], 0.200f, -32.877f),
                    rotacionEulerSnap = new Vector3(0f, 270f, 0f),
                    alturaPlanoY = 0.200f,
                    tamanoGuiaXZ = new Vector2(3.6f, 3.6f)
                });
            }

            // PASO 2: 12 Muros Perimetrales (4 Oeste, 6 Sur, 2 Este)
            float[] murosOesteZ = { -55.0014f, -40.0014f, -25.0014f, -10.0014f };
            for (int i = 0; i < murosOesteZ.Length; i++)
            {
                todosLosSlots.Add(new DefinicionSlotArmado
                {
                    idSlot = $"P2_MURO_O_{i + 1:D2}",
                    pasoIndice = 2,
                    tipoPieza = TipoPiezaArmado.MuroPerimetral,
                    etiquetaCota = $"Oeste X=-59.98 m, Z={murosOesteZ[i]:0.00} m",
                    posicionSnapMundo = new Vector3(-59.984f, 0f, murosOesteZ[i]),
                    rotacionEulerSnap = new Vector3(0f, 270f, 0f),
                    alturaPlanoY = 0f,
                    tamanoGuiaXZ = new Vector2(14.6f, 2.8f)
                });
            }

            float[] murosSurX = { -52.484f, -37.484f, -7.484f, 7.516f, 37.516f, 52.516f };
            for (int i = 0; i < murosSurX.Length; i++)
            {
                todosLosSlots.Add(new DefinicionSlotArmado
                {
                    idSlot = $"P2_MURO_S_{i + 1:D2}",
                    pasoIndice = 2,
                    tipoPieza = TipoPiezaArmado.MuroPerimetral,
                    etiquetaCota = $"Sur X={murosSurX[i]:0.00} m, Z=-62.50 m",
                    posicionSnapMundo = new Vector3(murosSurX[i], 0f, -62.5014f),
                    rotacionEulerSnap = new Vector3(0f, 180f, 0f),
                    alturaPlanoY = 0f,
                    tamanoGuiaXZ = new Vector2(14.6f, 2.8f)
                });
            }

            float[] murosEsteZ = { -55.0014f, -10.0014f };
            for (int i = 0; i < murosEsteZ.Length; i++)
            {
                todosLosSlots.Add(new DefinicionSlotArmado
                {
                    idSlot = $"P2_MURO_E_{i + 1:D2}",
                    pasoIndice = 2,
                    tipoPieza = TipoPiezaArmado.MuroPerimetral,
                    etiquetaCota = $"Este X=+60.02 m, Z={murosEsteZ[i]:0.00} m",
                    posicionSnapMundo = new Vector3(60.016f, 0f, murosEsteZ[i]),
                    rotacionEulerSnap = new Vector3(0f, 90f, 0f),
                    alturaPlanoY = 0f,
                    tamanoGuiaXZ = new Vector2(14.6f, 2.8f)
                });
            }

            // PASO 3: 4 Portones Industriales (2 Sur + 2 Este)
            todosLosSlots.Add(new DefinicionSlotArmado
            {
                idSlot = "P3_PORTON_S_01",
                pasoIndice = 3,
                tipoPieza = TipoPiezaArmado.PortonIndustrial,
                etiquetaCota = "Sur C2 (X=-22.48 m, Z=-62.50 m)",
                posicionSnapMundo = new Vector3(-22.484f, 0f, -62.5014f),
                rotacionEulerSnap = new Vector3(0f, 180f, 0f),
                alturaPlanoY = 0f,
                tamanoGuiaXZ = new Vector2(14.6f, 4.6f)
            });
            todosLosSlots.Add(new DefinicionSlotArmado
            {
                idSlot = "P3_PORTON_S_02",
                pasoIndice = 3,
                tipoPieza = TipoPiezaArmado.PortonIndustrial,
                etiquetaCota = "Sur C5 (X=+22.52 m, Z=-62.50 m)",
                posicionSnapMundo = new Vector3(22.516f, 0f, -62.5014f),
                rotacionEulerSnap = new Vector3(0f, 180f, 0f),
                alturaPlanoY = 0f,
                tamanoGuiaXZ = new Vector2(14.6f, 4.6f)
            });
            todosLosSlots.Add(new DefinicionSlotArmado
            {
                idSlot = "P3_PORTON_E_01",
                pasoIndice = 3,
                tipoPieza = TipoPiezaArmado.PortonIndustrial,
                etiquetaCota = "Este F1 (X=+60.02 m, Z=-40.00 m)",
                posicionSnapMundo = new Vector3(60.016f, 0f, -40.0014f),
                rotacionEulerSnap = new Vector3(0f, 90f, 0f),
                alturaPlanoY = 0f,
                tamanoGuiaXZ = new Vector2(14.6f, 4.6f)
            });
            todosLosSlots.Add(new DefinicionSlotArmado
            {
                idSlot = "P3_PORTON_E_02",
                pasoIndice = 3,
                tipoPieza = TipoPiezaArmado.PortonIndustrial,
                etiquetaCota = "Este F2 (X=+60.02 m, Z=-25.00 m)",
                posicionSnapMundo = new Vector3(60.016f, 0f, -25.0014f),
                rotacionEulerSnap = new Vector3(0f, 90f, 0f),
                alturaPlanoY = 0f,
                tamanoGuiaXZ = new Vector2(14.6f, 4.6f)
            });

            // PASO 4: 8 Muros de Muelle Norte (Z = -2.5014)
            for (int i = 0; i < 8; i++)
            {
                float x = -52.484f + i * 15.0f;
                todosLosSlots.Add(new DefinicionSlotArmado
                {
                    idSlot = $"P4_NORTE_{i + 1:D2}",
                    pasoIndice = 4,
                    tipoPieza = TipoPiezaArmado.MuroMuelleNorte,
                    etiquetaCota = $"Norte C{i} (X={x:0.00} m, Z=-2.50 m)",
                    posicionSnapMundo = new Vector3(x, 0f, -2.5014f),
                    rotacionEulerSnap = Vector3.zero,
                    alturaPlanoY = 0f,
                    tamanoGuiaXZ = new Vector2(14.6f, 2.8f)
                });
            }

            // PASO 5: 8 Cubiertas 15x60 m (Y = 15.340, Z = -32.5014)
            for (int i = 0; i < 8; i++)
            {
                float x = -52.484f + i * 15.0f;
                todosLosSlots.Add(new DefinicionSlotArmado
                {
                    idSlot = $"P5_TECHO_{i + 1:D2}",
                    pasoIndice = 5,
                    tipoPieza = TipoPiezaArmado.CubiertaNave,
                    etiquetaCota = $"Franja C{i} (X={x:0.00} m, Y=15.34 m)",
                    posicionSnapMundo = new Vector3(x, 15.340f, -32.5014f),
                    rotacionEulerSnap = Vector3.zero,
                    alturaPlanoY = 15.340f,
                    tamanoGuiaXZ = new Vector2(14.6f, 59.2f),
                    esPanelCubiertaLargo = true
                });
            }
        }
    }
}
