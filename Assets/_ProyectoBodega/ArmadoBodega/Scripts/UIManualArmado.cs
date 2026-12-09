using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProyectoBodega.ArmadoBodega
{
    /// <summary>
    /// Controlador de interfaz técnica del manual de armado paso a paso e inventario plegable por categorías.
    /// </summary>
    public class UIManualArmado : MonoBehaviour
    {
        [Header("Orquestador")]
        [SerializeField] private GestorGuiaArmado gestorArmado;

        [Header("Sector de Misión Actual")]
        [SerializeField] private TMP_Text txtPasoActual;
        [SerializeField] private TMP_Text txtTituloPaso;
        [SerializeField] private TMP_Text txtMisionPalabras;
        [SerializeField] private TMP_Text txtProgresoPaso;
        [SerializeField] private TMP_Text txtEstadoFeedback;

        [Header("Inventario Plegable de Categorías")]
        [SerializeField] private RectTransform rtPanelInventario;
        [SerializeField] private GameObject contenedorTarjetasInventario;
        [SerializeField] private Button btnToggleInventario;
        [SerializeField] private TMP_Text txtToggleInventario;
        [SerializeField] private TarjetaPiezaArrastrable[] tarjetasInventario;
        [SerializeField] private float alturaExpandidaInventario = 114f;
        [SerializeField] private float alturaMinimizadaInventario = 38f;

        [Header("Sello CHECK y Transición a Turno")]
        [SerializeField] private Image imgFondoSelloCheck;
        [SerializeField] private TMP_Text txtSelloCheck;
        [SerializeField] private Button btnPasarTurno;
        [SerializeField] private Image imgFondoBotonTurno;
        [SerializeField] private TMP_Text txtBotonTurno;

        private static readonly Color ColorCian = new Color(0.133f, 0.827f, 0.933f, 1f);
        private static readonly Color ColorVerde = new Color(0.063f, 0.725f, 0.506f, 1f);
        private static readonly Color ColorRojo = new Color(0.937f, 0.267f, 0.267f, 1f);
        private static readonly Color ColorTextoNeutro = new Color(0.84f, 0.90f, 0.96f, 1f);
        private static readonly Color ColorSelloPendiente = new Color(0.118f, 0.161f, 0.231f, 0.95f);
        private static readonly Color ColorSelloOk = new Color(0.039f, 0.325f, 0.235f, 0.95f);
        private static readonly Color ColorBtnBloqueado = new Color(0.180f, 0.224f, 0.290f, 1f);
        private static readonly Color ColorBtnActivo = new Color(0.055f, 0.569f, 0.400f, 1f);

        private bool inventarioExpandido = true;

        private void Awake()
        {
            if (btnPasarTurno != null)
            {
                btnPasarTurno.interactable = false;
            }
            AplicarEstadoPlegadoInventario(true);
        }

        private void OnEnable()
        {
            if (btnPasarTurno != null)
            {
                btnPasarTurno.onClick.RemoveListener(OnClickPasarTurno);
                btnPasarTurno.onClick.AddListener(OnClickPasarTurno);
            }

            if (btnToggleInventario != null)
            {
                btnToggleInventario.onClick.RemoveListener(ToggleInventario);
                btnToggleInventario.onClick.AddListener(ToggleInventario);
            }
        }

        private void OnDisable()
        {
            if (btnPasarTurno != null)
            {
                btnPasarTurno.onClick.RemoveListener(OnClickPasarTurno);
            }

            if (btnToggleInventario != null)
            {
                btnToggleInventario.onClick.RemoveListener(ToggleInventario);
            }
        }

        public void ToggleInventario()
        {
            AplicarEstadoPlegadoInventario(!inventarioExpandido);
        }

        public void ActualizarVistaPaso(MetadatosPasoArmado meta, int completadas, int totalPaso)
        {
            if (txtPasoActual != null)
            {
                txtPasoActual.text = $"PASO {meta.pasoIndice} / 5";
                txtPasoActual.color = ColorCian;
            }

            if (txtTituloPaso != null)
            {
                txtTituloPaso.text = meta.tituloPaso;
            }

            if (txtMisionPalabras != null)
            {
                txtMisionPalabras.text = meta.instruccion;
            }

            if (txtProgresoPaso != null)
            {
                int faltan = Mathf.Max(0, totalPaso - completadas);
                txtProgresoPaso.text = $"{completadas} / {totalPaso}  |  FALTAN {faltan}";
            }

            if (txtSelloCheck != null)
            {
                int pasosCompletos = Mathf.Max(0, meta.pasoIndice - 1);
                txtSelloCheck.text = $"PENDIENTE ({pasosCompletos}/5 PASOS)";
                txtSelloCheck.color = ColorTextoNeutro;
            }

            if (imgFondoSelloCheck != null)
            {
                imgFondoSelloCheck.color = ColorSelloPendiente;
            }

            if (btnPasarTurno != null)
            {
                btnPasarTurno.interactable = false;
            }

            if (imgFondoBotonTurno != null)
            {
                imgFondoBotonTurno.color = ColorBtnBloqueado;
            }

            if (txtBotonTurno != null)
            {
                txtBotonTurno.text = "INICIAR TURNO";
            }

            ActualizarEstadoFeedback("Misión activa — Selecciona la categoría correspondiente en el inventario.", false, false);
        }

        public void ActualizarInventarioCategorias(DatosCategoriaInventario[] categorias)
        {
            if (tarjetasInventario == null || categorias == null) return;

            for (int i = 0; i < tarjetasInventario.Length; i++)
            {
                TarjetaPiezaArrastrable tarjeta = tarjetasInventario[i];
                if (tarjeta == null) continue;

                for (int j = 0; j < categorias.Length; j++)
                {
                    if (tarjeta.TipoPieza == categorias[j].tipoPieza)
                    {
                        tarjeta.ConfigurarDatos(categorias[j]);
                        break;
                    }
                }
            }
        }

        public void ActualizarEstadoFeedback(string mensaje, bool esValido, bool esError)
        {
            if (txtEstadoFeedback == null) return;

            txtEstadoFeedback.text = mensaje;
            if (esValido)
            {
                txtEstadoFeedback.color = ColorVerde;
            }
            else if (esError)
            {
                txtEstadoFeedback.color = ColorRojo;
            }
            else
            {
                txtEstadoFeedback.color = ColorTextoNeutro;
            }
        }

        public void MostrarEstadoCompletado(int totalPiezasColocadas)
        {
            if (txtPasoActual != null)
            {
                txtPasoActual.text = "CHECK OK - 5 / 5";
                txtPasoActual.color = ColorVerde;
            }

            if (txtTituloPaso != null)
            {
                txtTituloPaso.text = "ESTRUCTURA 1:1 VERIFICADA";
            }

            if (txtMisionPalabras != null)
            {
                txtMisionPalabras.text = $"Montaje estructural completo ({totalPiezasColocadas} piezas) sin invadir zonas operativas. Listo para iniciar el turno.";
            }

            if (txtProgresoPaso != null)
            {
                txtProgresoPaso.text = $"{totalPiezasColocadas} / {totalPiezasColocadas} COMPLETO";
            }

            if (imgFondoSelloCheck != null)
            {
                imgFondoSelloCheck.color = ColorSelloOk;
            }

            if (txtSelloCheck != null)
            {
                txtSelloCheck.text = "CHECK: ESTRUCTURA VALIDADA";
                txtSelloCheck.color = ColorVerde;
            }

            if (btnPasarTurno != null)
            {
                btnPasarTurno.interactable = true;
            }

            if (imgFondoBotonTurno != null)
            {
                imgFondoBotonTurno.color = ColorBtnActivo;
            }

            if (txtBotonTurno != null)
            {
                txtBotonTurno.text = "INICIAR TURNO";
            }

            AplicarEstadoPlegadoInventario(false);
            ActualizarEstadoFeedback("CHECK OK — PLANO 1:1 VERIFICADO. Pulsa INICIAR TURNO para continuar.", true, false);
        }

        private void AplicarEstadoPlegadoInventario(bool expandido)
        {
            inventarioExpandido = expandido;

            if (contenedorTarjetasInventario != null)
            {
                contenedorTarjetasInventario.SetActive(expandido);
            }

            if (rtPanelInventario != null)
            {
                Vector2 size = rtPanelInventario.sizeDelta;
                size.y = expandido ? alturaExpandidaInventario : alturaMinimizadaInventario;
                rtPanelInventario.sizeDelta = size;
            }

            if (txtToggleInventario != null)
            {
                txtToggleInventario.text = expandido ? "Minimizar" : "Mostrar";
            }
        }

        private void OnClickPasarTurno()
        {
            if (gestorArmado != null)
            {
                gestorArmado.PasarAInicioDeTurno();
            }
        }
    }
}
