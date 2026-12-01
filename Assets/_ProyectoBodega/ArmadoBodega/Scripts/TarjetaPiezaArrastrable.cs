using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProyectoBodega.ArmadoBodega
{
    /// <summary>
    /// Tarjeta de inventario por categoría que inicia y coordina el drag & drop desde UI hacia la grilla cenital.
    /// </summary>
    public class TarjetaPiezaArrastrable : MonoBehaviour,
        IPointerDownHandler,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler,
        IPointerUpHandler,
        IPointerEnterHandler,
        IPointerExitHandler
    {
        [Header("Orquestación y Categoría")]
        [SerializeField] private GestorGuiaArmado gestorArmado;
        [SerializeField] private TipoPiezaArmado tipoPieza;

        [Header("Referencias Visuales de Tarjeta")]
        [SerializeField] private Image imgBorde;
        [SerializeField] private Image imgFondo;
        [SerializeField] private Image imgIcono;
        [SerializeField] private TMP_Text txtNombre;
        [SerializeField] private TMP_Text txtMedidas;
        [SerializeField] private TMP_Text txtRestantes;

        private static readonly Color ColorBordeNeutro = new Color(0.22f, 0.37f, 0.51f, 1f);
        private static readonly Color ColorBordeHover = new Color(0.24f, 0.72f, 0.92f, 1f);
        private static readonly Color ColorBordeCompletado = new Color(0.11f, 0.45f, 0.34f, 0.90f);
        private static readonly Color ColorBordeError = new Color(0.96f, 0.25f, 0.25f, 1f);
        private static readonly Color ColorFondoNeutro = new Color(0.082f, 0.137f, 0.212f, 0.96f);
        private static readonly Color ColorFondoCompletado = new Color(0.055f, 0.145f, 0.125f, 0.88f);
        private static readonly Color ColorRestantesActivo = new Color(0.220f, 0.741f, 0.973f, 1f);
        private static readonly Color ColorRestantesCompletado = new Color(0.204f, 0.827f, 0.600f, 1f);

        private bool categoriaCompletada;
        private bool punteroEncima;
        private float tiempoAlertaRoja;

        public TipoPiezaArmado TipoPieza => tipoPieza;

        private void Update()
        {
            if (tiempoAlertaRoja > 0f)
            {
                tiempoAlertaRoja -= Time.unscaledDeltaTime;
                if (tiempoAlertaRoja <= 0f)
                {
                    tiempoAlertaRoja = 0f;
                    RefrescarColoresEstado();
                }
            }
        }

        public void ConfigurarDatos(DatosCategoriaInventario datos)
        {
            categoriaCompletada = datos.completada;

            if (txtNombre != null)
            {
                txtNombre.text = datos.nombreCategoria;
            }

            if (txtMedidas != null)
            {
                txtMedidas.text = datos.medidasReferencia;
            }

            if (txtRestantes != null)
            {
                txtRestantes.text = datos.completada
                    ? "Completada (0)"
                    : $"Restantes: {datos.restantes}";
                txtRestantes.color = datos.completada ? ColorRestantesCompletado : ColorRestantesActivo;
            }

            if (imgIcono != null)
            {
                Color cIcono = imgIcono.color;
                cIcono.a = datos.completada ? 0.55f : 1f;
                imgIcono.color = cIcono;
            }

            if (tiempoAlertaRoja <= 0f)
            {
                RefrescarColoresEstado();
            }
        }

        public void MostrarRechazoBreve(float duracion = 0.5f)
        {
            tiempoAlertaRoja = Mathf.Max(0.15f, duracion);
            if (imgBorde != null)
            {
                imgBorde.color = ColorBordeError;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (gestorArmado == null) return;

            bool iniciada = gestorArmado.IniciarArrastreCategoria(tipoPieza, eventData.position);
            if (!iniciada)
            {
                MostrarRechazoBreve();
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (gestorArmado == null) return;

            gestorArmado.ActualizarArrastre(eventData.position);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (gestorArmado == null) return;

            gestorArmado.ActualizarArrastre(eventData.position);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (gestorArmado == null) return;

            gestorArmado.FinalizarArrastre(eventData.position);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (gestorArmado == null) return;

            gestorArmado.FinalizarArrastre(eventData.position);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            punteroEncima = true;
            if (tiempoAlertaRoja <= 0f)
            {
                RefrescarColoresEstado();
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            punteroEncima = false;
            if (tiempoAlertaRoja <= 0f)
            {
                RefrescarColoresEstado();
            }
        }

        private void RefrescarColoresEstado()
        {
            if (imgFondo != null)
            {
                imgFondo.color = categoriaCompletada ? ColorFondoCompletado : ColorFondoNeutro;
            }

            if (imgBorde != null)
            {
                if (categoriaCompletada)
                {
                    imgBorde.color = ColorBordeCompletado;
                }
                else
                {
                    imgBorde.color = punteroEncima ? ColorBordeHover : ColorBordeNeutro;
                }
            }
        }
    }
}
