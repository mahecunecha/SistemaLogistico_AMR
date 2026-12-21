using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

using System.Text;
using System.Threading.Tasks;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.AI;
using Debug = UnityEngine.Debug;

public class RobotManagerEVE : MonoBehaviour
{
    public static RobotManagerEVE Instance { get; private set; }

    public event System.Action OnMisionEvaluada;
    public event System.Action<bool> OnPausaCambiada;
    public event System.Action OnEstadoAdmisionJSONCambiado;
    public event System.Action<string> OnTurnoCerrado;
    public event System.Action OnTurnoReiniciado;

    private IReceptorMuelleM5 receptorSuscritoEventos;
    private IReceptorMuelleM5 receptorMuelleOverride;

    public IReceptorMuelleM5 ReceptorMuelleM5 =>
        receptorMuelleOverride ?? (gestorTMS != null ? (IReceptorMuelleM5)gestorTMS : ModuloDespachoTMS.Instance);

    public void ConfigurarReceptorMuelleM5(IReceptorMuelleM5 receptor)
    {
        receptorMuelleOverride = receptor;
        if (receptor is ModuloDespachoTMS tmsConcreto)
        {
            gestorTMS = tmsConcreto;
        }
        SuscribirEventosTMS();
    }

    private void NotificarCambioEstadoAdmisionJSON()
    {
        OnEstadoAdmisionJSONCambiado?.Invoke();
    }

    [Header("Waypoints de Vuelo")]
    public Transform[] waypoints;
    public float velocidadVuelo = 5f;
    private int indiceWaypointActual = 0;
    public int IndiceWaypointActual => indiceWaypointActual;
    private float parametroRielActual = 0f;
    private bool parametroRielInicializado = false;
    private double tiempoUltimaEvaluacionFlujo = -999.0;
    private bool tieneObjetivoFlujoActivo = false;
    private Vector3 puntoInteresFlujoCache = new Vector3(-26.5f, 1.5f, -18.0f);
    private float parametroRielObjetivoCache = 0f;
    private bool enDesplazamientoAcompanamiento = false;

    [Header("Arquitectura Energética WMS (IEC 61508)")]
    // EVE opera como Orquestador Maestro SIL-3 alimentado por Bus Aéreo PoE++ 48V DC continuo.
    // Disponibilidad 24/7 garantizada sin degradación química de celda, evitando Single Point of Failure.
    [Tooltip("Bus Aéreo PoE++ 48V DC Activo — Disponibilidad 24/7 Garantizada")]
    public string estadoAlimentacionWMS = "Bus Aéreo PoE++ 48V DC Activo — Disponibilidad 24/7 Garantizada";

    [Header("Confinamiento Aéreo Espacial (AABB)")]
    public const float LimiteXMin = -36.5f;
    public const float LimiteXMax = 12.5f;
    public const float AltitudMin = 9.20f;
    public const float AltitudMax = 10.00f;
    public const float LimiteZMin = -57.0f;
    public const float LimiteZMax = -8.0f;

    public const float RielXMin = -26.5f;
    public const float RielXMax = 11.0f;
    public const float RielZMin = -55.0f;
    public const float RielZMax = -10.0f;
    public const float RielAltitudNominal = 9.50f;
    public const float LongitudTramoOesteEste = RielZMax - RielZMin; // 45.0 m
    public const float LongitudTramoSurNorte = RielXMax - RielXMin;  // 37.5 m
    public const float PerimetroRielTotal = 2f * (LongitudTramoOesteEste + LongitudTramoSurNorte); // 165.0 m
    public const float HisteresisObjetivoFlujoSeg = 0.85f;
    public const float ZonaMuertaRielMetros = 2.0f;

    [Header("Integración TMS (Módulo 5)")]
    public ModuloDespachoTMS gestorTMS;

    [Header("Flota de Robots AMR")]
    public RobotAMR robotAMR_01;
    public RobotAMR robotAMR_02;
    public RobotAMR robotAMR_03;

    [Header("Base de Datos Local")]
    public Manifiesto manifiestoActual;
    public RobotAMR robotEjecutor;
    public RobotAMR amrEnAlertaBateria20;
    public int indicePedidoActual = 0;
    public bool turnoIniciado = false;
    private bool sesionOperativaIniciada = false;
    private bool relevo24_7Activo = false;
    private Dictionary<string, Transform> directorioBodega = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);

    public enum EstadoSlotInventario
    {
        Disponible,
        ReservadoEnCola,
        EnTransito,
        Entregado,
        Merma
    }

    public struct BalanceInventarioTurno
    {
        public int StockInicial;
        public int EnRack;
        public int Reservado;
        public int EnTransito;
        public int Entregado;
        public int Merma;
        public bool BalanceCerradoOk => (EnRack + Reservado + EnTransito + Entregado + Merma) == StockInicial;
    }

    public class RegistroSlotInventario
    {
        public string Coordenada;
        public string IdEstante;
        public string IdPalletStock;
        public string CodigoSKU;
        public string NombreProducto;
        public float PesoRealKg;
        public string MotivoMerma;
        public Transform EstanteRaiz;
        public Transform PuntoAcople;
        public Transform SlotTransform;
        public GameObject VisualPalletStock;
        public EstadoSlotInventario Estado;
        public string IdPalletAsignado;
    }

    // 14 estratos con media exacta 1,000.0 kg (divisor exacto de 42 slots/estante = 3 x 14)
    private static readonly float[] CatalogoPesosSlotKg =
    {
        850f, 860f, 880f, 900f, 920f, 945f, 970f, 990f, 1015f, 1045f, 1085f, 1130f, 1160f, 1250f
    };

    private static readonly (string sku, string nombre)[] CatalogoSkuEstantes =
    {
        ("AGU-RUB-330", "Cerveza Aguila Lata 330ml"),
        ("CLU-NEG-330", "Club Colombia Botella 330ml"),
        ("POK-CLA-330", "Poker Lata 330ml"),
        ("COS-BAC-330", "Costena Bacana 330ml"),
        ("AGU-LIG-330", "Cerveza Aguila Light 330ml"),
        ("CLU-DOR-330", "Club Colombia Dorada 330ml"),
        ("PON-MAL-330", "Pony Malta 330ml"),
        ("BBC-MON-330", "BBC Monserrate 330ml")
    };

    private readonly Dictionary<string, RegistroSlotInventario> inventarioSlotsBodega = new Dictionary<string, RegistroSlotInventario>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<RegistroSlotInventario>> slotsPorEstante = new Dictionary<string, List<RegistroSlotInventario>>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> aliasEstantesOperativos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> ordenEstantesOperativos = new List<string>(8);
    private readonly List<Pedido> colaPedidosPendientesWMS = new List<Pedido>();
    private bool inventarioEstanteriasActivo = false;

    public bool InventarioEstanteriasActivo => inventarioEstanteriasActivo;
    public int CapacidadTotalInventarioSlots => inventarioSlotsBodega.Count;
    public int StockDisponibleTotal => ContarSlotsPorEstado(EstadoSlotInventario.Disponible);
    public int StockReservadoTotal => ContarSlotsPorEstado(EstadoSlotInventario.ReservadoEnCola);
    public int StockEnTransitoTotal => ContarSlotsPorEstado(EstadoSlotInventario.EnTransito);
    public int StockReservadoOEnTransito => StockReservadoTotal + StockEnTransitoTotal;
    public int StockEntregadoTotal => ContarSlotsPorEstado(EstadoSlotInventario.Entregado);
    public int StockMermaTotal => ContarSlotsPorEstado(EstadoSlotInventario.Merma);
    public int CantidadEstantesOperativos => ordenEstantesOperativos.Count;
    public IReadOnlyDictionary<string, Transform> DirectorioBodega => directorioBodega;
    public IReadOnlyDictionary<string, RegistroSlotInventario> InventarioSlotsBodega => inventarioSlotsBodega;
    public IReadOnlyList<string> OrdenEstantesOperativos => ordenEstantesOperativos;
    public IReadOnlyList<Pedido> ColaPedidosPendientesWMS => colaPedidosPendientesWMS;

    public BalanceInventarioTurno ObtenerBalanceInventarioTurno()
    {
        int enRack = StockDisponibleTotal;
        int reservado = StockReservadoTotal;
        int enTransito = StockEnTransitoTotal;
        int entregado = StockEntregadoTotal;
        int merma = StockMermaTotal;
        int inicial = StockInicialTurno > 0 ? StockInicialTurno : inventarioSlotsBodega.Count;
        return new BalanceInventarioTurno
        {
            StockInicial = inicial,
            EnRack = enRack,
            Reservado = reservado,
            EnTransito = enTransito,
            Entregado = entregado,
            Merma = merma
        };
    }

    public float ObtenerPesoTotalColaPendienteKg()
    {
        float suma = 0f;
        for (int i = 0; i < colaPedidosPendientesWMS.Count; i++)
        {
            if (colaPedidosPendientesWMS[i] != null)
            {
                suma += colaPedidosPendientesWMS[i].peso_kg;
            }
        }
        return suma;
    }

    private static (string idPalletStock, string sku, string nombre, float pesoKg) GenerarMetadatosCatalogoSlot(string idEstante, int indiceEnEstante)
    {
        int idxEstante = 0;
        if (!string.IsNullOrEmpty(idEstante) && idEstante.Length >= 2 && (idEstante[0] == 'E' || idEstante[0] == 'e') && char.IsDigit(idEstante[1]))
        {
            idxEstante = Mathf.Clamp((idEstante[1] - '1'), 0, CatalogoSkuEstantes.Length - 1);
        }

        // gcd(5, 14) == 1 => cada estante de 42 slots recorre exactamente 3 veces todos los estratos (media exacta 1,000.0 kg)
        int idxPeso = ((indiceEnEstante * 5) + (idxEstante * 3)) % CatalogoPesosSlotKg.Length;
        float peso = CatalogoPesosSlotKg[idxPeso];

        string sku;
        string nombre;
        if (peso >= 1160f)
        {
            sku = "OKT-BAR-50L";
            nombre = "Oktoberfest Especial Barril 50L";
        }
        else
        {
            var cat = CatalogoSkuEstantes[idxEstante];
            sku = cat.sku;
            nombre = cat.nombre;
        }

        string idStock = $"STK-{idEstante}-{indiceEnEstante + 1:000}";
        return (idStock, sku, nombre, peso);
    }

    [Header("Cola Acumulativa WMS en Vivo")]
    public int palletsEnColaWMS = 0;
    public int palletsCompletadosTurno = 0;
    public bool flotaEscaladaDual = false;
    private List<Pedido> plantillaPedidosFisicos = new List<Pedido>();
    private readonly List<Pedido> colaPrioritariaReasignacion = new List<Pedido>();
    private readonly Queue<RobotAMR.PalletEnPasillo> colaPalletsEnPasillo = new Queue<RobotAMR.PalletEnPasillo>();
    private int indiceFilaManifiestoGlobal = 0;
    private double tiempoProximoDespachoPermitido = 0.0;
    private Coroutine rutinaHeadwayDespacho;
    private const float HeadwaySalidaSalaCargaSegundos = 5.0f;

    public int CantidadPalletsEnPasillo => colaPalletsEnPasillo.Count;

    // Seguridad Operativa, Ley de Continuidad y Bloqueo de Admisión
    public int contadorDescargasCriticasTurno { get; private set; } = 0;
    public int contadorFallasHardwareTurno { get; private set; } = 0;
    public int TotalIncidentesCriticosTurno => contadorDescargasCriticasTurno + contadorFallasHardwareTurno;
    public bool turnoEnFaseCritica { get; private set; } = false;
    public bool operacionDetenidaPorSeguridad { get; private set; } = false;
    public bool admisionNuevosPedidosBloqueada { get; private set; } = false;
    public bool turnoCerrado { get; private set; } = false;
    public string motivoFaseCritica { get; private set; } = string.Empty;
    public string motivoBloqueoAdmision { get; private set; } = string.Empty;
    public string motivoCierreTurno { get; private set; } = string.Empty;

    [Header("Zona Técnica / Mantenimiento (AMR Dañados)")]
    public Transform contenedorZonaTecnica;
    public Transform[] slotsZonaTecnica;
    private readonly HashSet<int> slotsTecnicosOcupados = new HashSet<int>();

    [Header("Trazabilidad LIFO Camión")]
    private Stack<Pedido> matrizLIFOCamion = new Stack<Pedido>();
    private List<GameObject> palletsEntregados = new List<GameObject>();
    private float pesoAcumuladoCamion = 0f;
    private const float CapacidadMaximaCamionKg = 12000f;

    public Stack<Pedido> MatrizLIFOCamion => matrizLIFOCamion;
    public float PesoAcumuladoCamion => pesoAcumuladoCamion;

    [Header("Simulacion de Incertidumbre ISO 3691-4")]
    public GameObject obstaculoPasilloISO;
    public DronMantenimiento dronMantenimiento;
    private bool despachandoDespejeISO = false;

    public enum EscenarioHorizonte { EscenarioA_InicioTurno, EscenarioB_Madrugada, EscenarioC_FinalTurno }
    public enum DecisionAdmisionSLA { Invalido, Aprobado1AMR, EscaladoDual2AMRs, Rechazado }

    public struct ResultadoEvaluacionSLA
    {
        public DecisionAdmisionSLA Decision;
        public int NuevosPallets;
        public int ProyeccionCola;
        public int CupoDisponibleActual;
        public float HorasRestantes;
        public float Capacidad1AMR;
        public float Capacidad2AMRs;
        public int AMRRequeridos;
        public float ETAHoras;
        public string FeedbackTecnico;
    }

    public struct ResultadoHorizonteO1
    {
        public EscenarioHorizonte Escenario;
        public float HoraTurnoActual;
        public float HorasRestantes;
        public int NuevosPedidos;
        public float EnergiaRequeridaSoC;
        public float EnergiaDisponibleSoC;
        public float DeficitSoC;
        public float PesoLoteKg;
        public int PedidosAbsorbibles;
        public int PedidosRezagados;
        public float PorcentajeCarryOver;
        public int AMRRequeridos;
        public string EtiquetaEscenario;
    }

    public ResultadoEvaluacionSLA UltimaEvaluacionSLA { get; private set; }

    // Simulador de Estrés de Flota (Industria 5.0 - O(1)) — Reloj oficial de solo lectura
    public float horaTurnoActual => RelojSimuladorTurno.HorasTranscurridas;
    public bool EnCompresionTemporalActiva => false;
    private bool alertaDemandaEnCurso = false;
    private bool alertaRiesgoSLAColaReportada = false;

    // Control Operativo en Vivo (Módulo 5 — Tope físico KMF 1500P-CB 1.25 m/s)
    public const float VelocidadNominalFlota = RobotAMR.VelocidadMaximaNominalKMF;
    public float VelocidadFlotaActual => VelocidadNominalFlota;
    public bool SimulacionPausada { get; private set; } = false;

    // Varianza industrial de peso por pedido (850-1250 kg, media exacta 1000 kg)
    private static readonly float[] EstratosPesoIndustrialKg = { 860f, 900f, 950f, 1000f, 1080f, 1210f };
    private int semillaVariacionPeso = 0;

    // Eficiencia Operativa Pura y Predictibilidad SLA (desacopladas)
    public enum EstadoPredictibilidadSLA
    {
        Standby,
        Viable,
        Ajustado,
        EnRiesgo
    }

    public const float UmbralEficienciaSegundoAMR = 85.0f;
    public const float UmbralEficienciaRepliegueBanca = 90.0f;
    public const float UmbralEficienciaDualBuzon = 78.0f;
    public const float UmbralMicroEsperaSeg = 5.0f;
    public const float VentanaPersistenciaAlertaEficienciaSeg = 6.0f;
    public const float VentanaHisteresisEscalamientoSeg = 4.0f;
    public const float VentanaHisteresisRepliegueSeg = 8.0f;
    public const float TasaNominalPalletHora1AMR = ModeloCicloETA.TasaNominalFisica1AMR;
    public const float TasaNominalFisica1AMR = ModeloCicloETA.TasaNominalFisica1AMR;
    public const float TasaNominalFisica2AMRs = ModeloCicloETA.TasaNominalFisica2AMRs;
    public const float TiempoCicloFisicoNominalSeg = ModeloCicloETA.TiempoCicloFisicoNominalSeg;
    public const float PesoPrioriBayesianoCiclos = 3.0f;
    public const float VentanaAutonomaBuffer1AMRHoras = 2.0f;
    public const float VentanaAutonomaBuffer2AMRsHoras = 3.5f;
    public const float DistanciaCicloReferenciaTramoM = 85.5f;
    public const float TiempoManiobraReferenciaSeg = 6.10f;

    public float EficienciaUnitariaAMR01 { get; private set; } = 100.0f;
    public float EficienciaUnitariaAMR02 { get; private set; } = 100.0f;
    public float EficienciaUnitariaAMR03 { get; private set; } = 100.0f;
    public float EficienciaPromedioDual { get; private set; } = 100.0f;
    public float EficienciaOperativaFlotaActiva => EficienciaPromedioDual;
    public float TasaRealFlotaPalHora { get; private set; } = 0f;
    public float ETAColaTurnoHoras { get; private set; } = 0f;
    public float MargenSLATurnoHoras { get; private set; } = RelojSimuladorTurno.DuracionOperativaTurnoHoras;
    public EstadoPredictibilidadSLA PredictibilidadSLATurno { get; private set; } = EstadoPredictibilidadSLA.Standby;
    public string ResumenPredictibilidadSLACorto { get; private set; } = "STANDBY • 0 PAL";
    public bool AlertaEficienciaDualActiva { get; private set; } = false;
    public string UltimoDiagnosticoEficienciaDual { get; private set; } = string.Empty;
    public bool ModoEmergenciaAMR03Activo { get; private set; } = false;
    public string MotivoEmergenciaAMR03 { get; private set; } = string.Empty;
    private bool alertaEficienciaDualReportadaEnEpisodio = false;
    private double tiempoProximaEvaluacionEficiencia = 0.0;
    private float ewmaEficienciaAMR01 = 100.0f;
    private float ewmaEficienciaAMR02 = 100.0f;
    private float ewmaEficienciaAMR03 = 100.0f;
    private float pesoUltimoActivoAMR01 = Pedido.PesoReferenciaBaseKg;
    private float pesoUltimoActivoAMR02 = Pedido.PesoReferenciaBaseKg;
    private float pesoUltimoActivoAMR03 = Pedido.PesoReferenciaBaseKg;
    private float tiempoBloqueoContinuoAMR01 = 0f;
    private float tiempoBloqueoContinuoAMR02 = 0f;
    private float tiempoBloqueoContinuoAMR03 = 0f;
    private float tiempoBajoUmbralEficienciaDual = 0f;
    private float tiempoCumplidoEscalamiento = 0f;
    private float tiempoCumplidoRepliegue = 0f;
    private double ultimoTimestampEvaluacionEficiencia = -1.0;

    // Productividad y Trazabilidad de Corrida (para informe normalizado CSV/JSON)
    public string RunIdActual { get; private set; } = string.Empty;
    public string HoraInicioTurnoTexto { get; private set; } = "18:00:00";
    public string IdLoteActivoActual { get; private set; } = "SIN_LOTE";
    public int StockInicialTurno { get; private set; } = 0;
    public int TotalLotesAdmitidosTurno { get; private set; } = 0;
    public int TotalLotesRechazadosTurno { get; private set; } = 0;
    public int TotalPalletsAdmitidosTurno { get; private set; } = 0;
    public int TotalPalletsRechazadosTurno { get; private set; } = 0;
    public float TiempoModoDualTurnoSeg { get; private set; } = 0f;
    public float TiempoOperativoTurnoSeg { get; private set; } = 0f;
    public float EficienciaOperativaPromedioTurno =>
        pesoTiempoEficienciaFlota > 0.001d
            ? (float)(sumaEficienciaFlotaPonderada / pesoTiempoEficienciaFlota)
            : EficienciaOperativaFlotaActiva;
    public bool ExportacionAutomaticaAlCierreHabilitada { get; set; } = true;
    public string UltimaRutaReporteExportado { get; private set; } = string.Empty;

    private readonly List<RegistroLoteTurno> historialLotesTurno = new List<RegistroLoteTurno>();
    public IReadOnlyList<RegistroLoteTurno> HistorialLotesTurno => historialLotesTurno;
    private double sumaEficienciaFlotaPonderada = 0d;
    private double pesoTiempoEficienciaFlota = 0d;
    private bool reporteCierreYaExportadoEnCorrida = false;

    public string GenerarNuevoRunId()
    {
        RunIdActual = $"RUN_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N").Substring(0, 4).ToUpperInvariant()}";
        return RunIdActual;
    }

    public float ObtenerEficienciaOperativaPorUnidad(RobotAMR amr)
    {
        if (amr == null) return EficienciaOperativaFlotaActiva;
        if (amr == robotAMR_01) return EficienciaUnitariaAMR01;
        if (amr == robotAMR_02) return EficienciaUnitariaAMR02;
        if (amr == robotAMR_03) return EficienciaUnitariaAMR03;
        return EficienciaOperativaFlotaActiva;
    }

    private static bool EsTitularEnContingencia(RobotAMR titular)
    {
        if (titular == null || !titular.gameObject.activeInHierarchy) return false;
        return !titular.EsRecuperableEnTurno ||
               titular.estadoActual == RobotAMR.EstadoRobot.Apagado ||
               titular.estadoActual == RobotAMR.EstadoRobot.Recargando ||
               titular.retornoACargaPostEntrega6 ||
               titular.relevoDiferidoPostEntrega ||
               titular.enPausaPreventivaBateria20;
    }

    public bool TieneContingenciaTitularActiva()
    {
        return EsTitularEnContingencia(robotAMR_01) || EsTitularEnContingencia(robotAMR_02);
    }

    public bool PuedeOperarAMR03EnPista()
    {
        return robotAMR_03 != null &&
               robotAMR_03.gameObject.activeInHierarchy &&
               ModoEmergenciaAMR03Activo &&
               robotAMR_03.EsRecuperableEnTurno &&
               robotAMR_03.estadoActual != RobotAMR.EstadoRobot.Apagado;
    }

    public bool AutorizarDespliegueEmergenciaAMR03(string motivo)
    {
        if (robotAMR_03 == null || !robotAMR_03.gameObject.activeInHierarchy ||
            !robotAMR_03.EsRecuperableEnTurno || robotAMR_03.estadoActual == RobotAMR.EstadoRobot.Apagado ||
            operacionDetenidaPorSeguridad || turnoEnFaseCritica)
        {
            return false;
        }

        bool estabaActivo = ModoEmergenciaAMR03Activo;
        ModoEmergenciaAMR03Activo = true;
        MotivoEmergenciaAMR03 = string.IsNullOrWhiteSpace(motivo)
            ? "Contingencia activa en unidad titular"
            : motivo.Trim();

        if (robotAMR_03.EnReservaBanca || robotAMR_03.RetiroABancaPendientePostEntrega || robotAMR_03.RetornandoABanca)
        {
            robotAMR_03.ReactivarDesdeBancaReserva();
        }

        RefrescarEstadoFlotaEnDashboard();
        if (!estabaActivo)
        {
            string msg = $"<color=#FACC15>[EMERGENCIA AMR-03 AUTORIZADA]:</color> {MotivoEmergenciaAMR03}. Unidad de reserva liberada para relevo.";
            DashboardUI.Instance?.RegistrarLog(msg);
            Debug.Log(msg);
        }
        return true;
    }

    public void RevocarEmergenciaYReplegarAMR03(string motivo)
    {
        bool estabaActivo = ModoEmergenciaAMR03Activo;
        ModoEmergenciaAMR03Activo = false;
        MotivoEmergenciaAMR03 = string.Empty;

        if (robotAMR_03 != null && robotAMR_03.gameObject.activeInHierarchy)
        {
            Vector3 posPad03 = ObtenerPosicionPadPorUnidad(robotAMR_03);
            if (robotAMR_03.estadoActual == RobotAMR.EstadoRobot.Inactivo)
            {
                robotAMR_03.EnviarABancaReserva(posPad03);
            }
            else
            {
                robotAMR_03.ProgramarRetiroABancaPostEntrega(posPad03);
            }
        }

        RefrescarEstadoFlotaEnDashboard();
        if (estabaActivo)
        {
            string detalle = string.IsNullOrWhiteSpace(motivo) ? "Sin contingencia titular activa" : motivo.Trim();
            string msg = $"<color=#38BDF8>[EMERGENCIA AMR-03 REVOCADA]:</color> {detalle}. Retornando a reserva exclusiva en Pad_Inductivo_03.";
            DashboardUI.Instance?.RegistrarLog(msg);
            Debug.Log(msg);
        }
    }

    private void BloquearAMR03EnReservaExclusiva()
    {
        ModoEmergenciaAMR03Activo = false;
        MotivoEmergenciaAMR03 = string.Empty;
        if (robotAMR_03 != null && robotAMR_03.gameObject.activeInHierarchy)
        {
            robotAMR_03.EnviarABancaReserva(ObtenerPosicionPadPorUnidad(robotAMR_03));
        }
    }

    private static bool EsTitularLibreYSanoParaRelevo(RobotAMR candidato, RobotAMR robotSaliente)
    {
        return candidato != null &&
               candidato != robotSaliente &&
               candidato.gameObject.activeInHierarchy &&
               candidato.EsRecuperableEnTurno &&
               candidato.estadoActual == RobotAMR.EstadoRobot.Inactivo &&
               !candidato.RetiroABancaPendientePostEntrega &&
               candidato.bateriaActual >= RobotAMR.UmbralSeguridadLiFePO4;
    }

    private void RegistrarRegistroLoteTurno(string idLote, int solicitados, int admitidos, float pesoPromedioKg, string decision, string motivo)
    {
        string idNorm = string.IsNullOrWhiteSpace(idLote) ? "SIN_LOTE" : idLote.Trim();
        int sol = Mathf.Max(0, solicitados);
        int adm = Mathf.Max(0, admitidos);
        bool aceptado = adm > 0;
        if (aceptado)
        {
            TotalLotesAdmitidosTurno++;
            TotalPalletsAdmitidosTurno += adm;
            TotalPalletsRechazadosTurno += Mathf.Max(0, sol - adm);
        }
        else
        {
            TotalLotesRechazadosTurno++;
            TotalPalletsRechazadosTurno += sol;
        }

        historialLotesTurno.Add(new RegistroLoteTurno
        {
            HoraTurno = RelojSimuladorTurno.HoraActualFormateada,
            IdLote = idNorm,
            PalletsSolicitados = sol,
            PalletsAdmitidos = adm,
            PesoPromedioKg = Mathf.Max(0f, pesoPromedioKg),
            Decision = string.IsNullOrEmpty(decision) ? (aceptado ? "ADMITIDO" : "RECHAZADO") : decision,
            Motivo = motivo ?? string.Empty
        });
    }

    private static float CalcularPesoTotalListaPedidos(List<Pedido> pedidos)
    {
        if (pedidos == null || pedidos.Count == 0) return 0f;
        float suma = 0f;
        for (int i = 0; i < pedidos.Count; i++)
        {
            Pedido p = pedidos[i];
            if (p != null) suma += p.peso_kg;
        }
        return suma;
    }

    public static float GenerarPesoIndustrialPedido(int indiceSecuencial, int variacionJitter = 0)
    {
        int idx = Mathf.Abs(indiceSecuencial) % EstratosPesoIndustrialKg.Length;
        float baseEstrato = EstratosPesoIndustrialKg[idx];
        int hash = ((indiceSecuencial * 73) ^ (variacionJitter * 31)) & 0x7FFFFFFF;
        float offset = ((hash % 9) - 4) * 5f; // -20 kg a +20 kg en pasos de 5 kg
        return Mathf.Clamp(Mathf.Round((baseEstrato + offset) / 5f) * 5f, Pedido.PesoMinimoIndustrialKg, Pedido.PesoMaximoIndustrialKg);
    }

    void Awake()
    {
        Instance = this;
        if (GetComponent<RelojSimuladorTurno>() == null)
        {
            gameObject.AddComponent<RelojSimuladorTurno>();
        }
        if (gestorTMS == null) gestorTMS = FindFirstObjectByType<ModuloDespachoTMS>();
        if (dronMantenimiento == null) dronMantenimiento = FindFirstObjectByType<DronMantenimiento>();
        if (robotAMR_01 == null)
        {
            GameObject r1 = GameObject.Find("Robot_AMR");
            if (r1 != null) robotAMR_01 = r1.GetComponent<RobotAMR>();
        }
        if (robotAMR_02 == null)
        {
            GameObject r2 = GameObject.Find("Robot_AMR_02");
            if (r2 != null) robotAMR_02 = r2.GetComponent<RobotAMR>();
        }
        if (robotAMR_03 == null)
        {
            GameObject r3 = GameObject.Find("Robot_AMR_03");
            if (r3 != null) robotAMR_03 = r3.GetComponent<RobotAMR>();
        }
        if (robotEjecutor == null) robotEjecutor = robotAMR_01;

        SuscribirEventosTMS();
        CargarManifiesto();
        if (string.IsNullOrEmpty(RunIdActual)) GenerarNuevoRunId();
        StockInicialTurno = CapacidadTotalInventarioSlots;
    }

    private void SuscribirEventosTMS()
    {
        if (receptorMuelleOverride == null && gestorTMS == null)
        {
            gestorTMS = ModuloDespachoTMS.Instance != null ? ModuloDespachoTMS.Instance : FindFirstObjectByType<ModuloDespachoTMS>();
        }
        IReceptorMuelleM5 receptorActual = ReceptorMuelleM5;
        if (receptorSuscritoEventos != receptorActual)
        {
            if (receptorSuscritoEventos != null)
            {
                receptorSuscritoEventos.OnMuellesDisponiblesNuevamente -= OnMuellesTMSDisponiblesNuevamente;
                receptorSuscritoEventos.OnEstibaConfirmadaEnCamion -= OnEstibaConfirmadaEnCamionTMS;
                receptorSuscritoEventos.OnEstadoClausuraMuelleCambiado -= OnEstadoClausuraMuelleTMSCambiado;
            }
            receptorSuscritoEventos = receptorActual;
        }
        if (receptorSuscritoEventos != null)
        {
            receptorSuscritoEventos.OnMuellesDisponiblesNuevamente -= OnMuellesTMSDisponiblesNuevamente;
            receptorSuscritoEventos.OnMuellesDisponiblesNuevamente += OnMuellesTMSDisponiblesNuevamente;
            receptorSuscritoEventos.OnEstibaConfirmadaEnCamion -= OnEstibaConfirmadaEnCamionTMS;
            receptorSuscritoEventos.OnEstibaConfirmadaEnCamion += OnEstibaConfirmadaEnCamionTMS;
            receptorSuscritoEventos.OnEstadoClausuraMuelleCambiado -= OnEstadoClausuraMuelleTMSCambiado;
            receptorSuscritoEventos.OnEstadoClausuraMuelleCambiado += OnEstadoClausuraMuelleTMSCambiado;
        }
    }

    private void OnEstadoClausuraMuelleTMSCambiado(int numeroCamion, bool clausurado, string motivo)
    {
        if (!turnoIniciado || turnoCerrado) return;
        ReevaluarMuellesEnFlotaActiva();
        EvaluarCierreTurnoSiCorresponde();
        NotificarCambioEstadoAdmisionJSON();
    }

    private void OnEstibaConfirmadaEnCamionTMS(Pedido pedidoEntregado, int numeroCamion, int slotLIFO)
    {
        ConfirmarDescuentoSlotEntregado(pedidoEntregado);
    }

    private void OnMuellesTMSDisponiblesNuevamente()
    {
        if (!turnoIniciado || turnoCerrado || operacionDetenidaPorSeguridad || turnoEnFaseCritica) return;

        ReevaluarMuellesEnFlotaActiva();
        if (palletsEnColaWMS > 0)
        {
            DespacharColaDisponible();
        }
    }

    void Start()
    {
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.O) && turnoIniciado && !SimulacionPausada)
        {
            InyectarObstaculoPasilloISO();
        }

        if (Input.GetKeyDown(KeyCode.I) && turnoIniciado && !SimulacionPausada)
        {
            if (!alertaDemandaEnCurso)
            {
                ProyectarEstresDeFlota(50);
            }
        }

        if (!turnoIniciado || SimulacionPausada) return;

        if (!turnoCerrado)
        {
            float dtRun = Time.deltaTime;
            TiempoOperativoTurnoSeg += dtRun;
            if (flotaEscaladaDual)
            {
                TiempoModoDualTurnoSeg += dtRun;
            }
            if (palletsEnColaWMS > 0 || ContarMisionesEnVuelo() > 0)
            {
                sumaEficienciaFlotaPonderada += EficienciaOperativaFlotaActiva * (double)dtRun;
                pesoTiempoEficienciaFlota += dtRun;
                robotAMR_01?.MetricasTurno.AcumularMuestraEficiencia(EficienciaUnitariaAMR01, dtRun);
                robotAMR_02?.MetricasTurno.AcumularMuestraEficiencia(EficienciaUnitariaAMR02, dtRun);
                robotAMR_03?.MetricasTurno.AcumularMuestraEficiencia(EficienciaUnitariaAMR03, dtRun);
            }
        }

        if (EvaluarCierreTurnoSiCorresponde())
        {
            return;
        }

        MoverPorWaypoints();

        if (RelojSimuladorTurno.SegundosTranscurridos >= tiempoProximaEvaluacionEficiencia)
        {
            tiempoProximaEvaluacionEficiencia = RelojSimuladorTurno.SegundosTranscurridos + 1.0;
            EvaluarEficienciaOperativaYEscalamiento(null, true, usarSuavizadoEWMA: true);
            EvaluarRiesgoCumplimientoColaEnTurno();

            if (!turnoCerrado && !operacionDetenidaPorSeguridad && !turnoEnFaseCritica &&
                palletsEnColaWMS > ContarMisionesEnVuelo() &&
                (ReceptorMuelleM5 == null || ReceptorMuelleM5.TieneAlgunMuelleAbierto()))
            {
                ReevaluarMuellesEnFlotaActiva();
                DespacharColaDisponible();
            }
        }
    }

    public bool AlternarPausaSimulacion()
    {
        EstablecerPausaSimulacion(!SimulacionPausada);
        return SimulacionPausada;
    }

    public void EstablecerPausaSimulacion(bool pausar)
    {
        if (!turnoIniciado) return;
        if (DashboardUI.Instance != null && DashboardUI.Instance.EsModalEmergenciaActivo()) return;
        if (SimulacionPausada == pausar && Mathf.Approximately(Time.timeScale, pausar ? 0f : 1f)) return;

        SimulacionPausada = pausar;
        Time.timeScale = pausar ? 0f : 1f;

        if (pausar)
        {
            DashboardUI.Instance?.RegistrarLog("<color=#F59E0B>[SCADA] Simulación PAUSADA por supervisor.</color>");
        }
        else
        {
            DashboardUI.Instance?.RegistrarLog("<color=#10B981>[SCADA] Simulación REANUDADA.</color>");
        }

        OnPausaCambiada?.Invoke(SimulacionPausada);
        DashboardUI.Instance?.ActualizarMarcadorNBAHud(true);
    }

    void OnDestroy()
    {
        if (receptorSuscritoEventos != null)
        {
            receptorSuscritoEventos.OnMuellesDisponiblesNuevamente -= OnMuellesTMSDisponiblesNuevamente;
            receptorSuscritoEventos.OnEstibaConfirmadaEnCamion -= OnEstibaConfirmadaEnCamionTMS;
            receptorSuscritoEventos.OnEstadoClausuraMuelleCambiado -= OnEstadoClausuraMuelleTMSCambiado;
            receptorSuscritoEventos = null;
        }
        if (Instance == this)
        {
            Instance = null;
        }
        Time.timeScale = 1f;
    }

    void OnApplicationQuit()
    {
        Time.timeScale = 1f;
    }

    public void ReiniciarContadoresIncidentesTurno()
    {
        colaPrioritariaReasignacion.Clear();
        colaPedidosPendientesWMS.Clear();
        colaPalletsEnPasillo.Clear();
        slotsTecnicosOcupados.Clear();
        contadorDescargasCriticasTurno = 0;
        contadorFallasHardwareTurno = 0;
        turnoEnFaseCritica = false;
        operacionDetenidaPorSeguridad = false;
        admisionNuevosPedidosBloqueada = false;
        turnoCerrado = false;
        ModoEmergenciaAMR03Activo = false;
        MotivoEmergenciaAMR03 = string.Empty;
        motivoFaseCritica = string.Empty;
        motivoBloqueoAdmision = string.Empty;
        motivoCierreTurno = string.Empty;
        EficienciaUnitariaAMR01 = 100.0f;
        EficienciaUnitariaAMR02 = 100.0f;
        EficienciaUnitariaAMR03 = 100.0f;
        EficienciaPromedioDual = 100.0f;
        TasaRealFlotaPalHora = 0f;
        ETAColaTurnoHoras = 0f;
        MargenSLATurnoHoras = RelojSimuladorTurno.HorasRestantesHastaCierre;
        PredictibilidadSLATurno = EstadoPredictibilidadSLA.Standby;
        ResumenPredictibilidadSLACorto = "STANDBY • 0 PAL";
        ewmaEficienciaAMR01 = 100.0f;
        ewmaEficienciaAMR02 = 100.0f;
        ewmaEficienciaAMR03 = 100.0f;
        pesoUltimoActivoAMR01 = Pedido.PesoReferenciaBaseKg;
        pesoUltimoActivoAMR02 = Pedido.PesoReferenciaBaseKg;
        pesoUltimoActivoAMR03 = Pedido.PesoReferenciaBaseKg;
        tiempoBloqueoContinuoAMR01 = 0f;
        tiempoBloqueoContinuoAMR02 = 0f;
        tiempoBloqueoContinuoAMR03 = 0f;
        tiempoBajoUmbralEficienciaDual = 0f;
        tiempoCumplidoEscalamiento = 0f;
        tiempoCumplidoRepliegue = 0f;
        tiempoProximaEvaluacionEficiencia = 0.0;
        ultimoTimestampEvaluacionEficiencia = -1.0;
        alertaRiesgoSLAColaReportada = false;
        AlertaEficienciaDualActiva = false;
        alertaEficienciaDualReportadaEnEpisodio = false;
        UltimoDiagnosticoEficienciaDual = string.Empty;
        GenerarNuevoRunId();
        HoraInicioTurnoTexto = RelojSimuladorTurno.HoraActualFormateada;
        IdLoteActivoActual = "SIN_LOTE";
        TotalLotesAdmitidosTurno = 0;
        TotalLotesRechazadosTurno = 0;
        TotalPalletsAdmitidosTurno = 0;
        TotalPalletsRechazadosTurno = 0;
        TiempoModoDualTurnoSeg = 0f;
        TiempoOperativoTurnoSeg = 0f;
        sumaEficienciaFlotaPonderada = 0d;
        pesoTiempoEficienciaFlota = 0d;
        reporteCierreYaExportadoEnCorrida = false;
        UltimaRutaReporteExportado = string.Empty;
        historialLotesTurno.Clear();
    }

    public void IniciarTurno()
    {
        if (turnoIniciado) return;
        SimulacionPausada = false;
        Time.timeScale = 1f;
        turnoIniciado = true;
        semillaVariacionPeso = UnityEngine.Random.Range(1, 997);
        sesionOperativaIniciada = true;
        palletsEnColaWMS = 0;
        palletsCompletadosTurno = 0;
        flotaEscaladaDual = false;
        indicePedidoActual = 0;
        indiceFilaManifiestoGlobal = 0;
        ReiniciarContadoresIncidentesTurno();
        RelojSimuladorTurno.ReiniciarRelojTurno(0.0f);
        StockInicialTurno = CapacidadTotalInventarioSlots > 0 ? CapacidadTotalInventarioSlots : StockDisponibleTotal;
        robotAMR_01?.MetricasTurno.Reiniciar(robotAMR_01.bateriaActual);
        robotAMR_02?.MetricasTurno.Reiniciar(robotAMR_02.bateriaActual);
        robotAMR_03?.MetricasTurno.Reiniciar(robotAMR_03.bateriaActual);
        relevo24_7Activo = false;
        BloquearAMR03EnReservaExclusiva();
        tiempoProximoDespachoPermitido = 0.0;
        if (rutinaHeadwayDespacho != null)
        {
            StopCoroutine(rutinaHeadwayDespacho);
            rutinaHeadwayDespacho = null;
        }

        DashboardUI.Instance?.ActualizarBannerTurno($"<b><color=#38BDF8>TURNO NOCTURNO:</color> {RelojSimuladorTurno.HoraActualFormateada} (Restan {RelojSimuladorTurno.TiempoRestanteFormateado} | Cierre {RelojSimuladorTurno.HoraCierreTurnoTexto}) | Química: <color=#F59E0B>LiFePO4</color> (80% - 20%)</b>");

        Debug.Log("<color=#10B981>[FLUJO]: 1. Turno iniciado en STANDBY. Esperando ingesta JSON ERP.</color>");

        Transform hudTransform = DashboardUI.Instance != null ? DashboardUI.Instance.transform.Find("HUD_Operativo") : null;
        if (hudTransform != null)
        {
            hudTransform.gameObject.SetActive(true);
        }
        else
        {
            GameObject hud = GameObject.Find("HUD_Operativo");
            if (hud != null) hud.SetActive(true);
        }

        // Arranque en blanco / Standby real
        SuscribirEventosTMS();
        InicializarInventarioEstanterias();
        ReceptorMuelleM5?.ReiniciarEstadoMuelles();
        FindFirstObjectByType<GeneradorTablaManifiesto>(FindObjectsInactive.Include)?.LimpiarTablaStandby();
        DashboardUI.Instance?.ConfigurarReservaAMR02(false);
        DashboardUI.Instance?.ConfigurarEstadoSoporteAMR03(false);
        RefrescarEstadoFlotaEnDashboard();

        DashboardUI.Instance?.MostrarPopUpEjecutivoSLA(
            "<color=#38BDF8>TURNO INICIADO EN STANDBY</color>",
            "Use [+] Cargar JSON ERP para inyectar órdenes a la cola WMS.",
            4.5f
        );

        DashboardUI.Instance?.RegistrarLog("<color=green>[WMS]:</color> Turno iniciado en STANDBY. Esperando ingesta de lotes JSON ERP.");
        DashboardUI.Instance?.RegistrarLog("<color=#38BDF8>[WMS ENERGÍA]:</color> Bus Aéreo PoE++ 48V DC Activo — Disponibilidad 24/7 Garantizada.");
        NotificarCambioEstadoAdmisionJSON();
    }

    public static GameObject ResolverVisualPalletSlot(Transform slotTransform)
    {
        if (slotTransform == null) return null;
        Transform stock = slotTransform.Find("Pallet_Stock");
        if (stock != null) return stock.gameObject;
        Transform cervezas = slotTransform.Find("PalletCervezas");
        if (cervezas != null) return cervezas.gameObject;
        if (slotTransform.childCount > 0) return slotTransform.GetChild(0).gameObject;
        return null;
    }

    private static string ResolverIdCanonicoEstante(string nombreEstante, int indiceSecuencial)
    {
        if (string.IsNullOrEmpty(nombreEstante)) return $"E{indiceSecuencial}";
        if (nombreEstante.Equals("ASRS_Estante_01", StringComparison.OrdinalIgnoreCase)) return "E1";
        if (nombreEstante.Equals("ASRS_Estante_Heroe", StringComparison.OrdinalIgnoreCase) ||
            nombreEstante.Equals("ASRS_Estante_02", StringComparison.OrdinalIgnoreCase)) return "E2";
        if (nombreEstante.Equals("ASRS_Estante_03", StringComparison.OrdinalIgnoreCase)) return "E3";
        if (nombreEstante.Equals("ASRS_Estante_04", StringComparison.OrdinalIgnoreCase)) return "E4";
        if (nombreEstante.Equals("ASRS_Estante_05", StringComparison.OrdinalIgnoreCase)) return "E5";
        if (nombreEstante.Equals("ASRS_Estante_06", StringComparison.OrdinalIgnoreCase)) return "E6";
        if (nombreEstante.Equals("ASRS_Estante_07", StringComparison.OrdinalIgnoreCase)) return "E7";
        if (nombreEstante.Equals("ASRS_Estante_08", StringComparison.OrdinalIgnoreCase)) return "E8";
        return $"E{indiceSecuencial}";
    }

    private static int ResolverOrdenCanonicoEstante(Transform estante)
    {
        if (estante == null) return 999;
        return estante.position.z >= RobotAMR.ZDivisoriaAvenidaCentral ? 0 : 1;
    }

    public int InicializarInventarioEstanterias()
    {
        inventarioSlotsBodega.Clear();
        slotsPorEstante.Clear();
        aliasEstantesOperativos.Clear();
        ordenEstantesOperativos.Clear();
        colaPedidosPendientesWMS.Clear();
        directorioBodega.Clear();
        inventarioEstanteriasActivo = false;

        GameObject fabrica = GameObject.Find("Fabrica_Bodega");
        Transform assetParent = fabrica != null ? fabrica.transform.Find("Asset") : null;
        if (assetParent == null)
        {
            return 0;
        }

        List<Transform> estantesEnEscena = new List<Transform>(8);
        for (int i = 0; i < assetParent.childCount; i++)
        {
            Transform hijo = assetParent.GetChild(i);
            if (hijo != null && hijo.gameObject.activeInHierarchy &&
                hijo.name.StartsWith("ASRS_Estante", StringComparison.OrdinalIgnoreCase))
            {
                estantesEnEscena.Add(hijo);
            }
        }

        if (estantesEnEscena.Count == 0)
        {
            return 0;
        }

        // Orden determinista: Batería Norte (E1..E4) y luego Batería Frontal/Sur (E5..E8), ambas Oeste -> Este
        estantesEnEscena.Sort((a, b) =>
        {
            int cmpBateria = ResolverOrdenCanonicoEstante(a).CompareTo(ResolverOrdenCanonicoEstante(b));
            return cmpBateria != 0 ? cmpBateria : a.position.x.CompareTo(b.position.x);
        });

        List<Transform> puntosAcople = new List<Transform>(estantesEnEscena.Count);
        string[] nombresNiveles = { "Nivel_1", "Nivel_2", "Nivel_3" };
        string[] nombresCarriles = { "Carril_Oeste", "Carril_Este" };

        for (int r = 0; r < estantesEnEscena.Count; r++)
        {
            Transform raizEstante = estantesEnEscena[r];
            string idEstante = ResolverIdCanonicoEstante(raizEstante.name, r + 1);
            Transform puntoAcople = raizEstante.Find("Ascensor_VLM/Punto_Acople_AMR");
            if (puntoAcople != null)
            {
                puntosAcople.Add(puntoAcople);
            }

            if (!ordenEstantesOperativos.Contains(idEstante))
            {
                ordenEstantesOperativos.Add(idEstante);
            }
            if (!slotsPorEstante.ContainsKey(idEstante))
            {
                slotsPorEstante[idEstante] = new List<RegistroSlotInventario>(48);
            }
            aliasEstantesOperativos[idEstante] = idEstante;
            aliasEstantesOperativos[raizEstante.name] = idEstante;
            if (idEstante.Equals("E2", StringComparison.OrdinalIgnoreCase))
            {
                aliasEstantesOperativos["ASRS_Estante_02"] = "E2";
            }

            for (int n = 0; n < nombresNiveles.Length; n++)
            {
                Transform nivelTr = raizEstante.Find(nombresNiveles[n]);
                if (nivelTr == null) continue;

                for (int c = 0; c < nombresCarriles.Length; c++)
                {
                    Transform carrilTr = nivelTr.Find(nombresCarriles[c]);
                    if (carrilTr == null) continue;

                    string codigoLado = (c == 0) ? "O" : "E";
                    int posEnCarril = 0;

                    for (int s = 0; s < carrilTr.childCount; s++)
                    {
                        Transform slotTr = carrilTr.GetChild(s);
                        if (slotTr == null) continue;
                        if (slotTr.name.StartsWith("Riel_", StringComparison.OrdinalIgnoreCase)) continue;

                        posEnCarril++;
                        bool esSlotNombradoExplicito = !slotTr.name.StartsWith("Pallet_Decorativo", StringComparison.OrdinalIgnoreCase);
                        string coord = esSlotNombradoExplicito
                            ? slotTr.name
                            : $"{idEstante}-N{n + 1}-{codigoLado}{posEnCarril:00}";

                        if (inventarioSlotsBodega.ContainsKey(coord))
                        {
                            coord = $"{idEstante}-{coord}";
                        }

                        GameObject visual = ResolverVisualPalletSlot(slotTr);
                        if (visual != null && !visual.activeSelf)
                        {
                            visual.SetActive(true);
                        }

                        int indiceEnEstante = slotsPorEstante[idEstante].Count;
                        var meta = GenerarMetadatosCatalogoSlot(idEstante, indiceEnEstante);
                        RegistroSlotInventario reg = new RegistroSlotInventario
                        {
                            Coordenada = coord,
                            IdEstante = idEstante,
                            IdPalletStock = meta.idPalletStock,
                            CodigoSKU = meta.sku,
                            NombreProducto = meta.nombre,
                            PesoRealKg = meta.pesoKg,
                            MotivoMerma = string.Empty,
                            EstanteRaiz = raizEstante,
                            PuntoAcople = puntoAcople,
                            SlotTransform = slotTr,
                            VisualPalletStock = visual,
                            Estado = EstadoSlotInventario.Disponible,
                            IdPalletAsignado = string.Empty
                        };

                        inventarioSlotsBodega[coord] = reg;
                        slotsPorEstante[idEstante].Add(reg);
                        directorioBodega[coord] = slotTr;
                    }
                }
            }
        }

        RobotAMR.RegistrarPuntosAcopleASRS(puntosAcople);
        inventarioEstanteriasActivo = inventarioSlotsBodega.Count > 0;
        if (StockInicialTurno <= 0)
        {
            StockInicialTurno = inventarioSlotsBodega.Count;
        }
        return inventarioSlotsBodega.Count;
    }

    public void RegistrarInventarioLogico(IEnumerable<(string coordenada, string idEstante, Transform slotTransform, Transform puntoAcople)> slots)
    {
        inventarioSlotsBodega.Clear();
        slotsPorEstante.Clear();
        aliasEstantesOperativos.Clear();
        ordenEstantesOperativos.Clear();
        colaPedidosPendientesWMS.Clear();
        directorioBodega.Clear();
        inventarioEstanteriasActivo = false;

        if (slots == null) return;

        List<Transform> puntosAcople = new List<Transform>();
        foreach (var item in slots)
        {
            if (string.IsNullOrWhiteSpace(item.coordenada) || string.IsNullOrWhiteSpace(item.idEstante)) continue;
            if (inventarioSlotsBodega.ContainsKey(item.coordenada)) continue;

            if (!ordenEstantesOperativos.Contains(item.idEstante))
            {
                ordenEstantesOperativos.Add(item.idEstante);
            }
            if (!slotsPorEstante.ContainsKey(item.idEstante))
            {
                slotsPorEstante[item.idEstante] = new List<RegistroSlotInventario>();
            }
            aliasEstantesOperativos[item.idEstante] = item.idEstante;
            if (item.slotTransform != null)
            {
                Transform raiz = RobotAMR.ObtenerRaizEstanteASRS(item.slotTransform);
                if (raiz != null)
                {
                    aliasEstantesOperativos[raiz.name] = item.idEstante;
                }
            }

            if (item.puntoAcople != null && !puntosAcople.Contains(item.puntoAcople))
            {
                puntosAcople.Add(item.puntoAcople);
            }

            GameObject visual = ResolverVisualPalletSlot(item.slotTransform);
            if (visual != null && !visual.activeSelf)
            {
                visual.SetActive(true);
            }

            int indiceEnEstante = slotsPorEstante[item.idEstante].Count;
            var meta = GenerarMetadatosCatalogoSlot(item.idEstante, indiceEnEstante);
            RegistroSlotInventario reg = new RegistroSlotInventario
            {
                Coordenada = item.coordenada,
                IdEstante = item.idEstante,
                IdPalletStock = meta.idPalletStock,
                CodigoSKU = meta.sku,
                NombreProducto = meta.nombre,
                PesoRealKg = meta.pesoKg,
                MotivoMerma = string.Empty,
                EstanteRaiz = RobotAMR.ObtenerRaizEstanteASRS(item.slotTransform),
                PuntoAcople = item.puntoAcople,
                SlotTransform = item.slotTransform,
                VisualPalletStock = visual,
                Estado = EstadoSlotInventario.Disponible,
                IdPalletAsignado = string.Empty
            };

            inventarioSlotsBodega[item.coordenada] = reg;
            slotsPorEstante[item.idEstante].Add(reg);
            if (item.slotTransform != null)
            {
                directorioBodega[item.coordenada] = item.slotTransform;
            }
        }

        if (puntosAcople.Count > 0)
        {
            RobotAMR.RegistrarPuntosAcopleASRS(puntosAcople);
        }
        inventarioEstanteriasActivo = inventarioSlotsBodega.Count > 0;
    }

    public int ContarSlotsPorEstado(EstadoSlotInventario estado)
    {
        int total = 0;
        foreach (var kvp in inventarioSlotsBodega)
        {
            if (kvp.Value != null && kvp.Value.Estado == estado)
            {
                total++;
            }
        }
        return total;
    }

    public int ContarStockDisponibleEnEstante(string idEstanteOAlias)
    {
        if (string.IsNullOrWhiteSpace(idEstanteOAlias)) return 0;
        if (!aliasEstantesOperativos.TryGetValue(idEstanteOAlias, out string idCanonico)) return 0;
        if (!slotsPorEstante.TryGetValue(idCanonico, out List<RegistroSlotInventario> lista)) return 0;

        int disponibles = 0;
        for (int i = 0; i < lista.Count; i++)
        {
            if (lista[i] != null && lista[i].Estado == EstadoSlotInventario.Disponible)
            {
                disponibles++;
            }
        }
        return disponibles;
    }

    public bool TryObtenerEstadoSlot(string coordenada, out EstadoSlotInventario estado)
    {
        if (!string.IsNullOrEmpty(coordenada) &&
            inventarioSlotsBodega.TryGetValue(coordenada, out RegistroSlotInventario reg) &&
            reg != null)
        {
            estado = reg.Estado;
            return true;
        }
        estado = EstadoSlotInventario.Disponible;
        return false;
    }

    public bool TryObtenerRegistroSlot(string coordenada, out RegistroSlotInventario registro)
    {
        if (!string.IsNullOrEmpty(coordenada) &&
            inventarioSlotsBodega.TryGetValue(coordenada, out registro) &&
            registro != null)
        {
            return true;
        }
        registro = null;
        return false;
    }

    public string ResolverIdEstanteDeCoordenada(string coordenada)
    {
        if (string.IsNullOrWhiteSpace(coordenada)) return string.Empty;
        if (inventarioSlotsBodega.TryGetValue(coordenada, out RegistroSlotInventario reg) && reg != null)
        {
            return reg.IdEstante;
        }
        if (aliasEstantesOperativos.TryGetValue(coordenada, out string idCanonico))
        {
            return idCanonico;
        }
        return string.Empty;
    }

    private string ResolverIdEstanteDeRobot(RobotAMR robot)
    {
        if (robot == null) return string.Empty;
        if (robot.PedidoActual != null && !string.IsNullOrEmpty(robot.PedidoActual.coordenada_bodega))
        {
            string idPorCoord = ResolverIdEstanteDeCoordenada(robot.PedidoActual.coordenada_bodega);
            if (!string.IsNullOrEmpty(idPorCoord)) return idPorCoord;
        }
        if (robot.DestinoActual != null)
        {
            Transform raiz = RobotAMR.ObtenerRaizEstanteASRS(robot.DestinoActual);
            if (raiz != null && aliasEstantesOperativos.TryGetValue(raiz.name, out string idPorRaiz))
            {
                return idPorRaiz;
            }
            if (raiz != null) return raiz.name;
        }
        return string.Empty;
    }

    public void NotificarSlotExtraidoEnTransito(Pedido pedido, Transform destinoSlot = null)
    {
        if (!inventarioEstanteriasActivo) return;

        RegistroSlotInventario reg = null;
        if (pedido != null && !string.IsNullOrEmpty(pedido.coordenada_bodega))
        {
            inventarioSlotsBodega.TryGetValue(pedido.coordenada_bodega, out reg);
        }
        if (reg == null && destinoSlot != null)
        {
            foreach (var kvp in inventarioSlotsBodega)
            {
                if (kvp.Value != null && kvp.Value.SlotTransform == destinoSlot)
                {
                    reg = kvp.Value;
                    break;
                }
            }
        }
        if (reg == null) return;

        if (reg.Estado != EstadoSlotInventario.Entregado && reg.Estado != EstadoSlotInventario.Merma)
        {
            reg.Estado = EstadoSlotInventario.EnTransito;
            if (pedido != null && !string.IsNullOrEmpty(pedido.id_pallet))
            {
                reg.IdPalletAsignado = pedido.id_pallet;
            }
        }
        if (reg.VisualPalletStock != null && reg.VisualPalletStock.activeSelf)
        {
            reg.VisualPalletStock.SetActive(false);
        }
        DashboardUI.Instance?.RefrescarVistaInventarioBodegaSiAbierta();
    }

    public bool ConfirmarDescuentoSlotEntregado(Pedido pedido)
    {
        if (!inventarioEstanteriasActivo || pedido == null) return false;

        RegistroSlotInventario reg = null;
        if (!string.IsNullOrEmpty(pedido.coordenada_bodega))
        {
            inventarioSlotsBodega.TryGetValue(pedido.coordenada_bodega, out reg);
        }
        if (reg == null && !string.IsNullOrEmpty(pedido.id_pallet))
        {
            foreach (var kvp in inventarioSlotsBodega)
            {
                if (kvp.Value != null && kvp.Value.IdPalletAsignado == pedido.id_pallet)
                {
                    reg = kvp.Value;
                    break;
                }
            }
        }
        if (reg == null) return false;

        reg.Estado = EstadoSlotInventario.Entregado;
        if (reg.VisualPalletStock != null && reg.VisualPalletStock.activeSelf)
        {
            reg.VisualPalletStock.SetActive(false);
        }
        DashboardUI.Instance?.RefrescarVistaInventarioBodegaSiAbierta();
        return true;
    }

    public bool RegistrarSlotComoMerma(Pedido pedido, string motivo)
    {
        if (!inventarioEstanteriasActivo || pedido == null) return false;

        RegistroSlotInventario reg = null;
        if (!string.IsNullOrEmpty(pedido.coordenada_bodega))
        {
            inventarioSlotsBodega.TryGetValue(pedido.coordenada_bodega, out reg);
        }
        if (reg == null && !string.IsNullOrEmpty(pedido.id_pallet_stock))
        {
            foreach (var kvp in inventarioSlotsBodega)
            {
                if (kvp.Value != null && string.Equals(kvp.Value.IdPalletStock, pedido.id_pallet_stock, StringComparison.OrdinalIgnoreCase))
                {
                    reg = kvp.Value;
                    break;
                }
            }
        }
        if (reg == null && !string.IsNullOrEmpty(pedido.id_pallet))
        {
            foreach (var kvp in inventarioSlotsBodega)
            {
                if (kvp.Value != null && string.Equals(kvp.Value.IdPalletAsignado, pedido.id_pallet, StringComparison.OrdinalIgnoreCase))
                {
                    reg = kvp.Value;
                    break;
                }
            }
        }
        if (reg == null) return false;

        return MarcarRegistroComoMerma(reg, motivo);
    }

    public bool RegistrarSlotComoMermaPorCoordenada(string coordenada, string motivo)
    {
        if (!inventarioEstanteriasActivo || string.IsNullOrWhiteSpace(coordenada)) return false;
        if (!inventarioSlotsBodega.TryGetValue(coordenada, out RegistroSlotInventario reg) || reg == null) return false;
        return MarcarRegistroComoMerma(reg, motivo);
    }

    private bool MarcarRegistroComoMerma(RegistroSlotInventario reg, string motivo)
    {
        if (reg == null || reg.Estado == EstadoSlotInventario.Entregado || reg.Estado == EstadoSlotInventario.Merma)
        {
            return false;
        }

        reg.Estado = EstadoSlotInventario.Merma;
        reg.MotivoMerma = string.IsNullOrWhiteSpace(motivo) ? "Baja operativa en turno" : motivo.Trim();
        if (reg.VisualPalletStock != null && reg.VisualPalletStock.activeSelf)
        {
            reg.VisualPalletStock.SetActive(false);
        }

        string msg = $"<color=#F97316>[INVENTARIO MERMA]:</color> Slot {reg.Coordenada} ({reg.IdPalletStock}, {reg.PesoRealKg:F0} kg) registrado como MERMA — {reg.MotivoMerma}.";
        DashboardUI.Instance?.RegistrarLog(msg);
        DashboardUI.Instance?.RefrescarVistaInventarioBodegaSiAbierta();
        return true;
    }

    private void RestaurarInventarioCompletoAlInicioTurno()
    {
        colaPedidosPendientesWMS.Clear();
        foreach (var kvp in inventarioSlotsBodega)
        {
            RegistroSlotInventario reg = kvp.Value;
            if (reg == null) continue;
            reg.Estado = EstadoSlotInventario.Disponible;
            reg.IdPalletAsignado = string.Empty;
            reg.MotivoMerma = string.Empty;
            if (reg.VisualPalletStock != null && !reg.VisualPalletStock.activeSelf)
            {
                reg.VisualPalletStock.SetActive(true);
            }
        }
        DashboardUI.Instance?.RefrescarVistaInventarioBodegaSiAbierta();
    }

    void CargarManifiesto()
    {
        string ruta = Path.Combine(Application.streamingAssetsPath, "manifiesto.json");
        plantillaPedidosFisicos.Clear();
        int slotsEscena = InicializarInventarioEstanterias();

        if (File.Exists(ruta))
        {
            string contenidoJson = File.ReadAllText(ruta);
            Manifiesto baseJson = JsonUtility.FromJson<Manifiesto>(contenidoJson);
            if (baseJson != null && baseJson.pedidos != null)
            {
                foreach (var pedido in baseJson.pedidos)
                {
                    if (pedido == null) continue;
                    plantillaPedidosFisicos.Add(pedido);
                    if (!string.IsNullOrEmpty(pedido.coordenada_bodega) && !directorioBodega.ContainsKey(pedido.coordenada_bodega))
                    {
                        GameObject destino = GameObject.Find(pedido.coordenada_bodega);
                        if (destino != null) directorioBodega.Add(pedido.coordenada_bodega, destino.transform);
                    }
                }
            }

            Debug.Log($"<color=green>EVE:</color> Directorio físico cacheado ({directorioBodega.Count} slots en {ordenEstantesOperativos.Count} estanterías; inventario={slotsEscena}). Sistema listo en Standby.");
        }
        else
        {
            Debug.LogError("EVE Error crítico: No se encontró el Manifiesto base en la ruta: " + ruta);
        }

        // Arranque sin lote activo cargado
        manifiestoActual = new Manifiesto { pedidos = new List<Pedido>() };
        palletsEnColaWMS = 0;
        flotaEscaladaDual = false;
    }

    public void RegistrarEntregaLIFO(Pedido pedidoEntregado, GameObject palletFisico)
    {
        if (pedidoEntregado == null) return;

        matrizLIFOCamion.Push(pedidoEntregado);
        pesoAcumuladoCamion += pedidoEntregado.peso_kg;

        Transform zonaCamionTransform = null;
        GameObject zonaObj = GameObject.Find("Zona_Camion");
        if (zonaObj != null) zonaCamionTransform = zonaObj.transform;

        if (palletFisico != null)
        {
            palletsEntregados.Add(palletFisico);

            if (zonaCamionTransform != null)
            {
                // Desemparentar del AMR preservando escala de mundo
                palletFisico.transform.SetParent(null, true);

                // Cuadrícula LIFO: acomodar a lo largo del eje Z del camión (de fondo a frente)
                int indiceLIFO = matrizLIFOCamion.Count; // 1, 2, 3...
                float zOffset = (2 - indiceLIFO) * 1.6f;
                float ySuperficie = zonaCamionTransform.position.y + 1.55f;

                Vector3 posicionLIFO = new Vector3(
                    zonaCamionTransform.position.x,
                    ySuperficie,
                    zonaCamionTransform.position.z + zOffset
                );

                palletFisico.transform.position = posicionLIFO;
                palletFisico.transform.rotation = zonaCamionTransform.rotation;
            }
        }

        DashboardUI.Instance?.RegistrarLog($"<color=cyan>[MATRIZ LIFO]:</color> Estiba {pedidoEntregado.id_pallet} apilada en Posición #{matrizLIFOCamion.Count} (Peso acumulado: {pesoAcumuladoCamion:F0} kg / {CapacidadMaximaCamionKg:F0} kg)");
        Debug.Log($"<color=cyan>[MATRIZ LIFO]:</color> Estiba {pedidoEntregado.id_pallet} apilada en Posición #{matrizLIFOCamion.Count}. Peso acumulado: {pesoAcumuladoCamion:F0} kg.");
        ConfirmarDescuentoSlotEntregado(pedidoEntregado);
    }

    public void ConfirmarEntregaExitosa(RobotAMR robotEntregador = null)
    {
        palletsEnColaWMS = Mathf.Max(0, palletsEnColaWMS - 1);
        palletsCompletadosTurno++;

        FindFirstObjectByType<GeneradorTablaManifiesto>(FindObjectsInactive.Include)?.ActualizarResumenColaEnVivo(palletsEnColaWMS);

        RobotAMR preferidoDespacho = robotEntregador;
        if (robotEntregador == robotAMR_03 && (!ModoEmergenciaAMR03Activo || !TieneContingenciaTitularActiva()))
        {
            RevocarEmergenciaYReplegarAMR03("Entrega completada por AMR-03 sin contingencia titular activa");
            preferidoDespacho = null;
        }

        if (palletsEnColaWMS > 0)
        {
            DespacharColaDisponible(preferidoDespacho);
        }
        else if (ContarMisionesEnVuelo() == 0)
        {
            FinalizarColaSinCerrarTurno();
        }

        EvaluarEficienciaOperativaYEscalamiento(null, permitirDespachoInmediato: false, usarSuavizadoEWMA: true);
        NotificarCambioEstadoAdmisionJSON();
    }

    public void ConfirmarEntregaYRetiroABanca(RobotAMR robotEntregador)
    {
        palletsEnColaWMS = Mathf.Max(0, palletsEnColaWMS - 1);
        palletsCompletadosTurno++;

        FindFirstObjectByType<GeneradorTablaManifiesto>(FindObjectsInactive.Include)?.ActualizarResumenColaEnVivo(palletsEnColaWMS);

        if (palletsEnColaWMS > 0)
        {
            DespacharColaDisponible(null);
        }
        else if (ContarMisionesEnVuelo() == 0)
        {
            FinalizarColaSinCerrarTurno();
        }

        EvaluarEficienciaOperativaYEscalamiento(null, permitirDespachoInmediato: false, usarSuavizadoEWMA: true);
        RefrescarEstadoFlotaEnDashboard();
        NotificarCambioEstadoAdmisionJSON();
    }

    private void FinalizarColaSinCerrarTurno()
    {
        flotaEscaladaDual = false;
        tiempoCumplidoEscalamiento = 0f;
        tiempoCumplidoRepliegue = 0f;
        alertaRiesgoSLAColaReportada = false;
        if (ModoEmergenciaAMR03Activo && !TieneContingenciaTitularActiva())
        {
            RevocarEmergenciaYReplegarAMR03("Cola WMS completada sin contingencia titular activa");
        }
        RefrescarEstadoFlotaEnDashboard();
        string msgColaFin = admisionNuevosPedidosBloqueada
            ? "<color=#F59E0B>[WMS CONTINUIDAD]:</color> Cola asignada completada. Admisión de pedidos nuevos bloqueada; turno permanece abierto hasta cierre formal."
            : "<color=green>[WMS]:</color> Cola WMS completada. Unidades en espera de nuevas órdenes ERP.";
        DashboardUI.Instance?.RegistrarLog(msgColaFin);
        Debug.Log(msgColaFin);
        EvaluarCierreTurnoSiCorresponde();
    }

    public void RegistrarPalletAbandonadoPorAborto(Pedido pedido, RobotAMR.PalletEnPasillo paquete)
    {
        EncolarCargaDeUnidadCaida(pedido, paquete);
    }

    public void NotificarMisionAbortada()
    {
        NotificarMisionAbortada(false, null);
    }

    public void NotificarMisionAbortada(bool conservarEnCola)
    {
        NotificarMisionAbortada(conservarEnCola, null);
    }

    public void NotificarMisionAbortada(bool conservarEnCola, Pedido pedidoDescartado)
    {
        DashboardUI.Instance?.RegistrarLog("<color=orange>[WMS]:</color> Misión abortada. Avanzando cola WMS.");
        if (!conservarEnCola)
        {
            if (pedidoDescartado != null && TryObtenerRegistroSlot(pedidoDescartado.coordenada_bodega, out RegistroSlotInventario reg))
            {
                if (reg.Estado == EstadoSlotInventario.EnTransito)
                {
                    RegistrarSlotComoMerma(pedidoDescartado, "Descarte definitivo tras aborto en tránsito");
                }
                else if (reg.Estado == EstadoSlotInventario.ReservadoEnCola)
                {
                    reg.Estado = EstadoSlotInventario.Disponible;
                    reg.IdPalletAsignado = string.Empty;
                    colaPedidosPendientesWMS.RemoveAll(p => p != null && string.Equals(p.coordenada_bodega, reg.Coordenada, StringComparison.OrdinalIgnoreCase));
                    DashboardUI.Instance?.RefrescarVistaInventarioBodegaSiAbierta();
                }
            }
            palletsEnColaWMS = Mathf.Max(0, palletsEnColaWMS - 1);
            FindFirstObjectByType<GeneradorTablaManifiesto>(FindObjectsInactive.Include)?.ActualizarResumenColaEnVivo(palletsEnColaWMS);
        }

        if (palletsEnColaWMS > 0)
        {
            DespacharColaDisponible();
        }
        else if (ContarMisionesEnVuelo() == 0)
        {
            flotaEscaladaDual = false;
            DashboardUI.Instance?.ConfigurarReservaAMR02(false);
            DashboardUI.Instance?.ConfigurarEstadoSoporteAMR03(false);
            DashboardUI.Instance?.RegistrarLog("<color=green>[WMS]:</color> Cola WMS completada (Con Reprogramaciones). Unidades en espera de nuevas órdenes ERP.");
            EvaluarCierreTurnoSiCorresponde();
        }

        NotificarCambioEstadoAdmisionJSON();
    }

    public bool EvaluarCierreTurnoSiCorresponde()
    {
        if (turnoCerrado) return true;
        if (!turnoIniciado && !sesionOperativaIniciada) return false;

        // Causa 1: Cumplimiento de jornada de 8 horas (02:00:00)
        if (RelojSimuladorTurno.TurnoSuperoCierre)
        {
            CerrarTurnoPorEVE($"Cumplimiento de jornada de 8 horas ({RelojSimuladorTurno.HoraCierreTurnoTexto}).");
            return true;
        }

        // Causa 2: Cero AMRs operativos o recuperables
        if (ContarAMRsRecuperablesEnTurno() == 0)
        {
            string causa = !string.IsNullOrEmpty(motivoFaseCritica)
                ? motivoFaseCritica
                : "Cero unidades AMR operativas o recuperables.";
            CerrarTurnoPorEVE(causa, mantenerModalFaseCritica: TotalIncidentesCriticosTurno > 0 || turnoEnFaseCritica);
            return true;
        }

        // Causa 3: Los 3 muelles (01, 02 y 03) clausurados por incidente
        IReceptorMuelleM5 tms = ReceptorMuelleM5;
        if (tms != null && tms.TodosLosMuellesClausuradosPorIncidente())
        {
            string causaMuelles = "Bloqueo total de despacho: los 3 muelles (01, 02 y 03) quedaron clausurados por incidente.";
            CerrarTurnoPorEVE(causaMuelles);
            return true;
        }

        return false;
    }

    public void CerrarTurnoPorEVE(string motivoCierre, bool mantenerModalFaseCritica = false)
    {
        if (turnoCerrado) return;

        if (SimulacionPausada)
        {
            SimulacionPausada = false;
            Time.timeScale = 1f;
            OnPausaCambiada?.Invoke(false);
        }

        if (rutinaHeadwayDespacho != null)
        {
            StopCoroutine(rutinaHeadwayDespacho);
            rutinaHeadwayDespacho = null;
        }

        turnoCerrado = true;
        turnoIniciado = false;
        admisionNuevosPedidosBloqueada = true;
        motivoCierreTurno = !string.IsNullOrEmpty(motivoCierre) ? motivoCierre : "Se cierra turno operativo.";
        if (string.IsNullOrEmpty(motivoBloqueoAdmision))
        {
            motivoBloqueoAdmision = motivoCierreTurno;
        }

        string horaCierre = RelojSimuladorTurno.HoraActualFormateada;
        string msgLog = $"<color=#F59E0B><b>[SE CIERRA TURNO — {horaCierre}]:</b></color> {motivoCierreTurno} Nuevos despachos bloqueados hasta reiniciar.";
        Debug.Log(msgLog);
        DashboardUI.Instance?.RegistrarLog(msgLog);
        DashboardUI.Instance?.RegistrarFeedbackSupervisor($"[SE CIERRA TURNO — {horaCierre}]: {motivoCierreTurno}");
        DashboardUI.Instance?.ActualizarBannerTurno($"<b><color=#EF4444>SE CIERRA TURNO ({horaCierre}):</color> DESPACHOS DETENIDOS — PULSE REINICIAR TURNO</b>");

        if (!mantenerModalFaseCritica)
        {
            RobotAMR[] flota = new RobotAMR[] { robotAMR_01, robotAMR_02, robotAMR_03 };
            for (int i = 0; i < flota.Length; i++)
            {
                RobotAMR r = flota[i];
                if (r != null && r.EsRecuperableEnTurno && r.estadoActual != RobotAMR.EstadoRobot.Recargando && r.estadoActual != RobotAMR.EstadoRobot.Apagado)
                {
                    r.EnviarACargaInductiva(ObtenerPosicionPadPorUnidad(r));
                }
            }
            DirectorCinematico.Instance?.ActivarVistaGeneralFinDeTurno();
        }

        DashboardUI.Instance?.NotificarCierreTurnoEVE(motivoCierreTurno, mantenerModalFaseCritica);
        NotificarCambioEstadoAdmisionJSON();
        ActualizarPredictibilidadSLATurno();

        if (Application.isPlaying && ExportacionAutomaticaAlCierreHabilitada && !reporteCierreYaExportadoEnCorrida)
        {
            reporteCierreYaExportadoEnCorrida = true;
            var resultadoExportacion = ExportadorTelemetriaCSV.ExportarPaqueteProductividad(out _, motivoDisparo: "CIERRE_AUTOMATICO");
            UltimaRutaReporteExportado = resultadoExportacion.CarpetaCorrida;
        }

        OnTurnoCerrado?.Invoke(motivoCierreTurno);
    }

    private void FinalizarTurnoYRetornarACarga(string mensajeCierre)
    {
        CerrarTurnoPorEVE(mensajeCierre);
    }

    public void ReiniciarEstadoPorCompilacion()
    {
        StopAllCoroutines();
        rutinaHeadwayDespacho = null;
        despachandoDespejeISO = false;
        alertaDemandaEnCurso = false;
        Time.timeScale = 1f;
        SimulacionPausada = false;

        LimpiarResiduosEscenaTurno();

        turnoCerrado = false;
        turnoIniciado = false;
        sesionOperativaIniciada = false;
        motivoCierreTurno = string.Empty;
        palletsEnColaWMS = 0;
        palletsCompletadosTurno = 0;
        flotaEscaladaDual = false;
        indicePedidoActual = 0;
        indiceFilaManifiestoGlobal = 0;
        relevo24_7Activo = false;
        ModoEmergenciaAMR03Activo = false;
        MotivoEmergenciaAMR03 = string.Empty;
        tiempoProximoDespachoPermitido = 0.0;
        ReiniciarContadoresIncidentesTurno();
        RelojSimuladorTurno.ReiniciarRelojTurno(0.0f);
        StockInicialTurno = CapacidadTotalInventarioSlots > 0 ? CapacidadTotalInventarioSlots : StockDisponibleTotal;
        robotAMR_01?.MetricasTurno.Reiniciar(robotAMR_01.bateriaActual);
        robotAMR_02?.MetricasTurno.Reiniciar(robotAMR_02.bateriaActual);
        robotAMR_03?.MetricasTurno.Reiniciar(robotAMR_03.bateriaActual);
        RobotAMR.LimpiarEstaticosTrafico();
        ReiniciarPosicionYRielEVE();
    }

    public void ReiniciarTurnoCompleto()
    {
        StopAllCoroutines();
        rutinaHeadwayDespacho = null;
        despachandoDespejeISO = false;
        alertaDemandaEnCurso = false;
        SimulacionPausada = false;
        Time.timeScale = 1f;
        OnPausaCambiada?.Invoke(false);

        LimpiarResiduosEscenaTurno();

        turnoCerrado = false;
        turnoIniciado = false;
        motivoCierreTurno = string.Empty;
        palletsEnColaWMS = 0;
        palletsCompletadosTurno = 0;
        flotaEscaladaDual = false;
        indicePedidoActual = 0;
        indiceFilaManifiestoGlobal = 0;
        relevo24_7Activo = false;
        ModoEmergenciaAMR03Activo = false;
        MotivoEmergenciaAMR03 = string.Empty;
        tiempoProximoDespachoPermitido = 0.0;
        amrEnAlertaBateria20 = null;
        robotEjecutor = robotAMR_01;
        ReiniciarContadoresIncidentesTurno();
        RelojSimuladorTurno.ReiniciarRelojTurno(0.0f);
        StockInicialTurno = CapacidadTotalInventarioSlots > 0 ? CapacidadTotalInventarioSlots : StockDisponibleTotal;
        robotAMR_01?.MetricasTurno.Reiniciar(robotAMR_01.bateriaActual);
        robotAMR_02?.MetricasTurno.Reiniciar(robotAMR_02.bateriaActual);
        robotAMR_03?.MetricasTurno.Reiniciar(robotAMR_03.bateriaActual);
        RobotAMR.LimpiarEstaticosTrafico();
        ReiniciarPosicionYRielEVE();

        manifiestoActual = new Manifiesto { pedidos = new List<Pedido>() };
        matrizLIFOCamion.Clear();
        pesoAcumuladoCamion = 0f;

        if (receptorMuelleOverride == null && gestorTMS == null)
        {
            gestorTMS = ModuloDespachoTMS.Instance != null ? ModuloDespachoTMS.Instance : FindFirstObjectByType<ModuloDespachoTMS>();
        }
        ReceptorMuelleM5?.ReiniciarEstadoMuelles();
        dronMantenimiento?.ReiniciarBaseYEstado();

        GestorAudioSCADA audio = GestorAudioSCADA.Instance != null ? GestorAudioSCADA.Instance : FindFirstObjectByType<GestorAudioSCADA>(FindObjectsInactive.Include);
        audio?.SilenciarAlarmaFabrica();

        RobotAMR[] flota = new RobotAMR[] { robotAMR_01, robotAMR_02, robotAMR_03 };
        for (int i = 0; i < flota.Length; i++)
        {
            RobotAMR r = flota[i];
            if (r != null)
            {
                r.ReiniciarEstadoUnidadTurno(ObtenerPosicionPadPorUnidad(r));
            }
        }

        DashboardUI.Instance?.LimpiarUIAlReiniciarTurno();
        IniciarTurno();
        OnTurnoReiniciado?.Invoke();
    }

    private void LimpiarResiduosEscenaTurno()
    {
        while (colaPalletsEnPasillo.Count > 0)
        {
            RobotAMR.PalletEnPasillo p = colaPalletsEnPasillo.Dequeue();
            if (p != null)
            {
                if (p.stockOcultadoOriginal != null)
                {
                    p.stockOcultadoOriginal.SetActive(true);
                }
                if (p.palletGO != null)
                {
                    if (Application.isPlaying) Destroy(p.palletGO);
                    else DestroyImmediate(p.palletGO);
                }
            }
        }

        for (int i = 0; i < palletsEntregados.Count; i++)
        {
            if (palletsEntregados[i] != null)
            {
                if (Application.isPlaying) Destroy(palletsEntregados[i]);
                else DestroyImmediate(palletsEntregados[i]);
            }
        }
        palletsEntregados.Clear();

        foreach (var kvp in directorioBodega)
        {
            if (kvp.Value == null) continue;
            GameObject visual = ResolverVisualPalletSlot(kvp.Value);
            if (visual != null && !visual.activeSelf)
            {
                visual.SetActive(true);
            }
        }
        RestaurarInventarioCompletoAlInicioTurno();

        if (obstaculoPasilloISO != null && obstaculoPasilloISO.activeSelf)
        {
            obstaculoPasilloISO.transform.SetParent(null, true);
            obstaculoPasilloISO.SetActive(false);
        }
    }

    private int ContarMisionesEnVuelo()
    {
        int enVuelo = 0;
        if (EstaEnMisionActiva(robotAMR_01)) enVuelo++;
        if (EstaEnMisionActiva(robotAMR_02)) enVuelo++;
        if (EstaEnMisionActiva(robotAMR_03)) enVuelo++;
        return enVuelo;
    }

    private static bool EstaEnMisionActiva(RobotAMR robot)
    {
        if (robot == null) return false;
        return robot.estadoActual == RobotAMR.EstadoRobot.En_Transito ||
               robot.estadoActual == RobotAMR.EstadoRobot.Extrayendo ||
               robot.estadoActual == RobotAMR.EstadoRobot.Transportando ||
               robot.estadoActual == RobotAMR.EstadoRobot.Entregando ||
               robot.estadoActual == RobotAMR.EstadoRobot.Interrumpido;
    }

    private int ObtenerCuposMaximosPiso()
    {
        ObtenerEstadoFlotaReal(out int operativosPiso, out bool tieneSoporteDedicado);
        if (operativosPiso <= 0) return 0;
        int deseados = (flotaEscaladaDual || (!tieneSoporteDedicado && palletsEnColaWMS > 1)) ? 2 : 1;
        return Mathf.Clamp(deseados, 1, operativosPiso);
    }

    private void DespacharColaDisponible(RobotAMR robotPreferido = null)
    {
        if (turnoCerrado || operacionDetenidaPorSeguridad || turnoEnFaseCritica) return;
        if (palletsEnColaWMS <= 0) return;
        if (colaPalletsEnPasillo.Count == 0 && colaPrioritariaReasignacion.Count == 0 &&
            colaPedidosPendientesWMS.Count == 0 &&
            (plantillaPedidosFisicos == null || plantillaPedidosFisicos.Count == 0))
        {
            return;
        }

        int iteracionesSeguridad = 4;
        while (palletsEnColaWMS > ContarMisionesEnVuelo() && ContarMisionesEnVuelo() < ObtenerCuposMaximosPiso() && iteracionesSeguridad-- > 0)
        {
            RobotAMR objetivo = SeleccionarSiguienteRobotLibre(robotPreferido);
            robotPreferido = null;

            if (objetivo == null) break;

            bool enSalaCarga = objetivo.transform.position.z < RobotAMR.ZUmbralPortico;
            if (enSalaCarga && RelojSimuladorTurno.SegundosTranscurridos < tiempoProximoDespachoPermitido)
            {
                if (rutinaHeadwayDespacho == null)
                {
                    rutinaHeadwayDespacho = StartCoroutine(EsperarHeadwayYDespachar());
                }
                break;
            }

            if (!DespacharPedidoARobot(objetivo))
            {
                break;
            }
        }
    }

    private IEnumerator EsperarHeadwayYDespachar()
    {
        while (turnoIniciado && !turnoCerrado && !SimulacionPausada &&
               RelojSimuladorTurno.SegundosTranscurridos < tiempoProximoDespachoPermitido)
        {
            yield return null;
        }
        rutinaHeadwayDespacho = null;
        if (!turnoCerrado && !operacionDetenidaPorSeguridad && !turnoEnFaseCritica && palletsEnColaWMS > 0)
        {
            DespacharColaDisponible();
        }
    }

    private bool EstaDisponibleParaDespacho(RobotAMR robot)
    {
        if (robot == null) return false;
        if (robot == robotAMR_03 && !PuedeOperarAMR03EnPista()) return false;
        return robot.gameObject.activeInHierarchy &&
               robot.EsRecuperableEnTurno &&
               robot.estadoActual == RobotAMR.EstadoRobot.Inactivo &&
               !robot.EnReservaBanca &&
               !robot.RetiroABancaPendientePostEntrega &&
               !robot.RetornandoABanca;
    }

    private RobotAMR ActivarUnidadDisponibleDesdeBanca(RobotAMR preferido = null)
    {
        RobotAMR[] candidatos = new RobotAMR[] { preferido, robotAMR_02, robotAMR_03, robotAMR_01 };
        for (int i = 0; i < candidatos.Length; i++)
        {
            RobotAMR r = candidatos[i];
            if (r == null || !r.gameObject.activeInHierarchy || !r.EsRecuperableEnTurno) continue;
            if (r == robotAMR_03 && !PuedeOperarAMR03EnPista()) continue;
            if (r.EnReservaBanca && !r.RetiroABancaPendientePostEntrega && r.estadoActual == RobotAMR.EstadoRobot.Inactivo)
            {
                r.ReactivarDesdeBancaReserva();
                RefrescarEstadoFlotaEnDashboard();
                return r;
            }
        }
        return null;
    }

    private RobotAMR ElegirUnidadParaBancaPostEntrega()
    {
        // Elegir de forma simétrica la unidad excedente manteniendo al menos 1 AMR sano operando en piso
        RobotAMR[] candidatos = new RobotAMR[] { robotAMR_03, robotAMR_02, robotAMR_01 };
        RobotAMR ejecutorPrioritario = (relevo24_7Activo && robotAMR_02 != null && robotAMR_02.EsRecuperableEnTurno)
            ? robotAMR_02
            : ((robotAMR_01 != null && robotAMR_01.EsRecuperableEnTurno) ? robotAMR_01 : null);

        for (int i = 0; i < candidatos.Length; i++)
        {
            RobotAMR r = candidatos[i];
            if (r == null || !r.gameObject.activeInHierarchy || !r.EsRecuperableEnTurno) continue;
            if (r == ejecutorPrioritario) continue;
            if (r.EnReservaBanca || r.RetiroABancaPendientePostEntrega || r.RetornandoABanca) continue;
            if (r.estadoActual == RobotAMR.EstadoRobot.Inactivo ||
                r.estadoActual == RobotAMR.EstadoRobot.En_Transito ||
                r.estadoActual == RobotAMR.EstadoRobot.Extrayendo ||
                r.estadoActual == RobotAMR.EstadoRobot.Transportando ||
                r.estadoActual == RobotAMR.EstadoRobot.Entregando)
            {
                return r;
            }
        }
        return null;
    }

    public void EnviarUnidadABancaDeReserva(RobotAMR unidad)
    {
        if (unidad == null || !unidad.gameObject.activeInHierarchy) return;
        unidad.ProgramarRetiroABancaPostEntrega(ObtenerPosicionPadPorUnidad(unidad));
        RefrescarEstadoFlotaEnDashboard();
    }

    private RobotAMR SeleccionarSiguienteRobotLibre(RobotAMR preferido)
    {
        if (preferido == robotAMR_03 && !PuedeOperarAMR03EnPista())
        {
            preferido = null;
        }

        if (EstaDisponibleParaDespacho(preferido))
        {
            if (flotaEscaladaDual) return preferido;
            if (preferido == robotAMR_03 && PuedeOperarAMR03EnPista()) return preferido;
            if (relevo24_7Activo && preferido == robotAMR_02) return preferido;
            if (!relevo24_7Activo && preferido == robotAMR_01) return preferido;
        }

        if (flotaEscaladaDual)
        {
            if (EstaDisponibleParaDespacho(robotAMR_01)) return robotAMR_01;
            if (EstaDisponibleParaDespacho(robotAMR_02)) return robotAMR_02;
            if (PuedeOperarAMR03EnPista() && EstaDisponibleParaDespacho(robotAMR_03))
            {
                RefrescarEstadoFlotaEnDashboard();
                return robotAMR_03;
            }

            RobotAMR desdeBancaDual = ActivarUnidadDisponibleDesdeBanca(preferido);
            if (desdeBancaDual != null) return desdeBancaDual;
            return null;
        }

        RobotAMR ejecutorActual = (relevo24_7Activo && robotAMR_02 != null && robotAMR_02.EsRecuperableEnTurno)
            ? robotAMR_02
            : ((robotAMR_01 != null && robotAMR_01.EsRecuperableEnTurno) ? robotAMR_01 : robotEjecutor);

        if (EstaDisponibleParaDespacho(ejecutorActual))
        {
            return ejecutorActual;
        }

        // Selección simétrica entre titulares cuando la unidad principal está cargando/fuera o en relevo;
        // AMR-03 solo entra si el modo emergencia fue autorizado explícitamente.
        if (EstaDisponibleParaDespacho(robotAMR_02)) return robotAMR_02;
        if (EstaDisponibleParaDespacho(robotAMR_01)) return robotAMR_01;
        if (PuedeOperarAMR03EnPista() && EstaDisponibleParaDespacho(robotAMR_03))
        {
            RefrescarEstadoFlotaEnDashboard();
            return robotAMR_03;
        }

        RobotAMR desdeBancaSingle = ActivarUnidadDisponibleDesdeBanca(preferido);
        if (desdeBancaSingle != null) return desdeBancaSingle;

        return null;
    }

    private HashSet<string> ObtenerEstantesOcupadosPorOtrosAMRs(RobotAMR robotExcluido)
    {
        HashSet<string> ocupados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        RobotAMR[] flota = new RobotAMR[] { robotAMR_01, robotAMR_02, robotAMR_03 };
        for (int i = 0; i < flota.Length; i++)
        {
            RobotAMR otro = flota[i];
            if (otro == null || otro == robotExcluido || !otro.gameObject.activeInHierarchy) continue;

            if (otro.estadoActual == RobotAMR.EstadoRobot.En_Transito ||
                otro.estadoActual == RobotAMR.EstadoRobot.Extrayendo ||
                otro.EstaEvacuandoEstacionASRS())
            {
                string idEstante = ResolverIdEstanteDeRobot(otro);
                if (!string.IsNullOrEmpty(idEstante))
                {
                    ocupados.Add(idEstante);
                }
            }
        }
        return ocupados;
    }

    private int SeleccionarIndicePedidoBalanceado(List<Pedido> lista, HashSet<string> estantesOcupados)
    {
        if (lista == null || lista.Count == 0) return -1;

        if (estantesOcupados != null && estantesOcupados.Count > 0)
        {
            for (int i = 0; i < lista.Count; i++)
            {
                Pedido p = lista[i];
                if (p == null) continue;
                string idEstante = ResolverIdEstanteDeCoordenada(p.coordenada_bodega);
                if (!string.IsNullOrEmpty(idEstante) && !estantesOcupados.Contains(idEstante))
                {
                    return i;
                }
            }
        }

        return 0;
    }

    public Pedido SeleccionarSiguientePedidoBalanceado(RobotAMR robotDestino, out bool desdeReasignacion, out int indiceEnLista)
    {
        HashSet<string> ocupados = ObtenerEstantesOcupadosPorOtrosAMRs(robotDestino);

        if (colaPrioritariaReasignacion.Count > 0)
        {
            desdeReasignacion = true;
            indiceEnLista = SeleccionarIndicePedidoBalanceado(colaPrioritariaReasignacion, ocupados);
            return indiceEnLista >= 0 ? colaPrioritariaReasignacion[indiceEnLista] : null;
        }

        if (colaPedidosPendientesWMS.Count > 0)
        {
            desdeReasignacion = false;
            indiceEnLista = SeleccionarIndicePedidoBalanceado(colaPedidosPendientesWMS, ocupados);
            return indiceEnLista >= 0 ? colaPedidosPendientesWMS[indiceEnLista] : null;
        }

        desdeReasignacion = false;
        indiceEnLista = -1;
        return null;
    }

    private bool DespacharPedidoARobot(RobotAMR robot)
    {
        if (turnoCerrado || operacionDetenidaPorSeguridad || turnoEnFaseCritica) return false;
        if (robot == null || !robot.EsRecuperableEnTurno || robot.estadoActual != RobotAMR.EstadoRobot.Inactivo) return false;
        if (robot == robotAMR_03 && !PuedeOperarAMR03EnPista()) return false;

        if (colaPalletsEnPasillo.Count > 0)
        {
            RobotAMR.PalletEnPasillo paquete = colaPalletsEnPasillo.Peek();
            if (DespacharRecoleccionPalletEnPasillo(robot, paquete))
            {
                colaPalletsEnPasillo.Dequeue();
                return true;
            }
            return false;
        }

        Pedido pedido = SeleccionarSiguientePedidoBalanceado(robot, out bool desdeColaReasignacion, out int indiceElegido);
        bool desdeColaInventario = !desdeColaReasignacion && pedido != null && indiceElegido >= 0;

        if (pedido != null && pedido.peso_kg <= 0f)
        {
            pedido.peso_kg = Pedido.PesoReferenciaBaseKg;
        }

        if (pedido == null)
        {
            if (inventarioEstanteriasActivo)
            {
                return false;
            }
            if (plantillaPedidosFisicos == null || plantillaPedidosFisicos.Count == 0)
            {
                return false;
            }

            Pedido plantilla = plantillaPedidosFisicos[Mathf.Abs(indicePedidoActual) % plantillaPedidosFisicos.Count];
            float pesoAsignado = GenerarPesoIndustrialPedido(indicePedidoActual, semillaVariacionPeso);
            string idPallet = $"PAL-{8491 + indicePedidoActual}";
            pedido = plantilla != null
                ? plantilla.ClonarConPeso(pesoAsignado, idPallet)
                : new Pedido
                {
                    id_pallet = idPallet,
                    nombre_producto = "Carga Industrial",
                    codigo_sku = "SKU-STD",
                    peso_kg = pesoAsignado,
                    coordenada_bodega = "P1-C1-F1"
                };
        }

        bool ok = DespacharPedidoEspecificoARobot(robot, pedido);
        if (ok)
        {
            if (desdeColaReasignacion && indiceElegido >= 0 && indiceElegido < colaPrioritariaReasignacion.Count)
            {
                colaPrioritariaReasignacion.RemoveAt(indiceElegido);
            }
            else if (desdeColaInventario && indiceElegido >= 0 && indiceElegido < colaPedidosPendientesWMS.Count)
            {
                colaPedidosPendientesWMS.RemoveAt(indiceElegido);
                indicePedidoActual++;
            }
            else
            {
                indicePedidoActual++;
            }

            EvaluarEficienciaOperativaYEscalamiento(pedido, permitirDespachoInmediato: false, usarSuavizadoEWMA: true);
        }
        return ok;
    }

    private bool DespacharRecoleccionPalletEnPasillo(RobotAMR robot, RobotAMR.PalletEnPasillo paquete)
    {
        if (turnoCerrado || operacionDetenidaPorSeguridad || turnoEnFaseCritica) return false;
        if (robot == null || paquete == null || paquete.pedido == null) return false;
        if (!robot.EsRecuperableEnTurno || robot.estadoActual != RobotAMR.EstadoRobot.Inactivo) return false;
        if (robot == robotAMR_03 && !PuedeOperarAMR03EnPista()) return false;

        if (robot.transform.position.z < RobotAMR.ZUmbralPortico)
        {
            tiempoProximoDespachoPermitido = RelojSimuladorTurno.SegundosTranscurridos + HeadwaySalidaSalaCargaSegundos;
        }

        if (robot == robotAMR_03)
        {
            DashboardUI.Instance?.ConfigurarEstadoSoporteAMR03(true);
        }

        int filaSecuencial = paquete.indiceFilaManifiesto;
        if (filaSecuencial < 0)
        {
            filaSecuencial = indiceFilaManifiestoGlobal++;
            var generadorTabla = FindFirstObjectByType<GeneradorTablaManifiesto>(FindObjectsInactive.Include);
            if (generadorTabla != null)
            {
                filaSecuencial = generadorTabla.AsegurarFilaOperativaParaMision(filaSecuencial, paquete.pedido, palletsEnColaWMS);
            }
        }

        bool ok = robot.AsignarMisionRecoleccionPasillo(paquete, filaSecuencial);
        if (ok)
        {
            robotEjecutor = robot;
            OnMisionEvaluada?.Invoke();
        }
        return ok;
    }

    private bool DespacharPedidoEspecificoARobot(RobotAMR robot, Pedido pedido)
    {
        if (turnoCerrado || operacionDetenidaPorSeguridad || turnoEnFaseCritica) return false;
        if (robot == null || pedido == null || !robot.EsRecuperableEnTurno) return false;
        if (robot.estadoActual != RobotAMR.EstadoRobot.Inactivo) return false;
        if (robot == robotAMR_03 && !PuedeOperarAMR03EnPista()) return false;

        if (robot.transform.position.z < RobotAMR.ZUmbralPortico)
        {
            tiempoProximoDespachoPermitido = RelojSimuladorTurno.SegundosTranscurridos + HeadwaySalidaSalaCargaSegundos;
        }

        if (robot == robotAMR_03)
        {
            DashboardUI.Instance?.ConfigurarEstadoSoporteAMR03(true);
        }

        directorioBodega.TryGetValue(pedido.coordenada_bodega, out Transform destino);
        if (destino == null && !string.IsNullOrEmpty(pedido.coordenada_bodega))
        {
            GameObject go = GameObject.Find(pedido.coordenada_bodega);
            if (go != null)
            {
                destino = go.transform;
                directorioBodega[pedido.coordenada_bodega] = destino;
            }
        }

        int numCamion = 1;
        int slot = 0;
        IReceptorMuelleM5 receptorM5 = ReceptorMuelleM5;
        if (receptorM5 != null)
        {
            Transform muelleDestino = receptorM5.ConsultarMuelleDestino(pedido, out numCamion, out slot);
            if (muelleDestino == null)
            {
                return false;
            }
            robot.zonaTransferencia = muelleDestino;
            robot.numCamionAsignado = numCamion;
            robot.slotLIFOAsignado = slot;
        }

        if (destino == null)
        {
            robot.slotLIFOAsignado = 0;
            if (receptorM5 != null && slot > 0) receptorM5.CancelarReservaSlot(numCamion, slot);
            robot.AsignarMision(pedido, null, -1);
            return false;
        }

        int filaSecuencial = indiceFilaManifiestoGlobal++;
        var generadorTabla = FindFirstObjectByType<GeneradorTablaManifiesto>(FindObjectsInactive.Include);
        if (generadorTabla != null)
        {
            filaSecuencial = generadorTabla.AsegurarFilaOperativaParaMision(filaSecuencial, pedido, palletsEnColaWMS);
        }

        robotEjecutor = robot;
        OnMisionEvaluada?.Invoke();
        robot.AsignarMision(pedido, destino, filaSecuencial);
        return true;
    }

    public Vector3 ObtenerSiguienteSlotZonaTecnica(RobotAMR amr)
    {
        Vector3[] fallbacks = new Vector3[]
        {
            new Vector3(-34.50f, 0.25886f, -40.50f),
            new Vector3(-32.00f, 0.25886f, -40.50f),
            new Vector3(-29.50f, 0.25886f, -40.50f)
        };

        int indicePreferido = 0;
        if (amr != null)
        {
            if (amr == robotAMR_03 || (!string.IsNullOrEmpty(amr.idRobot) && amr.idRobot.EndsWith("03")) || amr.gameObject.name.Contains("03"))
            {
                indicePreferido = 2;
            }
            else if (amr == robotAMR_02 || (!string.IsNullOrEmpty(amr.idRobot) && amr.idRobot.EndsWith("02")) || amr.gameObject.name.Contains("02"))
            {
                indicePreferido = 1;
            }
        }

        int indiceElegido = indicePreferido;
        if (slotsTecnicosOcupados.Contains(indiceElegido))
        {
            for (int i = 0; i < 3; i++)
            {
                if (!slotsTecnicosOcupados.Contains(i))
                {
                    indiceElegido = i;
                    break;
                }
            }
        }
        slotsTecnicosOcupados.Add(indiceElegido);

        if (slotsZonaTecnica != null && indiceElegido >= 0 && indiceElegido < slotsZonaTecnica.Length && slotsZonaTecnica[indiceElegido] != null)
        {
            Vector3 p = slotsZonaTecnica[indiceElegido].position;
            return new Vector3(p.x, 0.25886f, p.z);
        }

        GameObject goSlot = GameObject.Find($"Slot_Tecnico_0{indiceElegido + 1}");
        if (goSlot != null)
        {
            Vector3 p = goSlot.transform.position;
            return new Vector3(p.x, 0.25886f, p.z);
        }

        return fallbacks[Mathf.Clamp(indiceElegido, 0, fallbacks.Length - 1)];
    }

    public Vector3 ObtenerPosicionPadPorUnidad(RobotAMR amr)
    {
        string nombrePad = "Pad_Inductivo_01";
        Vector3 fallback = new Vector3(28.00f, 0.25886f, -54.80f);

        if (amr != null)
        {
            bool es03 = (amr == robotAMR_03) ||
                        (!string.IsNullOrEmpty(amr.idRobot) && amr.idRobot.EndsWith("03")) ||
                        amr.gameObject.name.Contains("03");
            bool es02 = !es03 && ((amr == robotAMR_02) ||
                        (!string.IsNullOrEmpty(amr.idRobot) && amr.idRobot.EndsWith("02")) ||
                        amr.gameObject.name.Contains("02"));

            if (es03)
            {
                nombrePad = "Pad_Inductivo_03";
                fallback = new Vector3(40.00f, 0.25886f, -54.80f);
            }
            else if (es02)
            {
                nombrePad = "Pad_Inductivo_02";
                fallback = new Vector3(34.00f, 0.25886f, -57.40f);
            }
        }

        GameObject goPad = GameObject.Find(nombrePad);
        if (goPad != null)
        {
            Vector3 p = goPad.transform.position;
            return new Vector3(p.x, 0.25886f, p.z);
        }
        return fallback;
    }

    public void AutorizarOverrideBateria()
    {
        DashboardUI.Instance?.MostrarEmergencia(false);

        RobotAMR objetivo = (amrEnAlertaBateria20 != null && amrEnAlertaBateria20.estadoActual == RobotAMR.EstadoRobot.Interrumpido)
            ? amrEnAlertaBateria20
            : ((robotEjecutor != null && robotEjecutor.estadoActual == RobotAMR.EstadoRobot.Interrumpido)
                ? robotEjecutor
                : (robotAMR_01 != null && robotAMR_01.estadoActual == RobotAMR.EstadoRobot.Interrumpido
                    ? robotAMR_01
                    : (robotAMR_02 != null && robotAMR_02.estadoActual == RobotAMR.EstadoRobot.Interrumpido
                        ? robotAMR_02
                        : (robotAMR_03 != null && robotAMR_03.estadoActual == RobotAMR.EstadoRobot.Interrumpido
                            ? robotAMR_03
                            : amrEnAlertaBateria20))));

        if (objetivo != null)
        {
            objetivo.EjecutarOverride();
        }
        else if (robotEjecutor != null)
        {
            robotEjecutor.EjecutarOverride();
        }

        amrEnAlertaBateria20 = null;
    }

    public void EjecutarRelevoFlota24_7()
    {
        DashboardUI.Instance?.MostrarEmergencia(false);

        RobotAMR robotSaliente = (amrEnAlertaBateria20 != null && amrEnAlertaBateria20.estadoActual == RobotAMR.EstadoRobot.Interrumpido)
            ? amrEnAlertaBateria20
            : ((robotEjecutor != null && robotEjecutor.estadoActual == RobotAMR.EstadoRobot.Interrumpido)
                ? robotEjecutor
                : (robotAMR_01 != null && robotAMR_01.estadoActual == RobotAMR.EstadoRobot.Interrumpido
                    ? robotAMR_01
                    : (robotAMR_02 != null && robotAMR_02.estadoActual == RobotAMR.EstadoRobot.Interrumpido
                        ? robotAMR_02
                        : (robotAMR_03 != null && robotAMR_03.estadoActual == RobotAMR.EstadoRobot.Interrumpido
                            ? robotAMR_03
                            : (robotAMR_01 != null ? robotAMR_01 : robotEjecutor)))));

        RobotAMR robotRelevo = null;
        if (EsTitularLibreYSanoParaRelevo(robotAMR_02, robotSaliente))
        {
            if (robotAMR_02.EnReservaBanca) robotAMR_02.ReactivarDesdeBancaReserva();
            robotRelevo = robotAMR_02;
        }
        else if (EsTitularLibreYSanoParaRelevo(robotAMR_01, robotSaliente))
        {
            if (robotAMR_01.EnReservaBanca) robotAMR_01.ReactivarDesdeBancaReserva();
            robotRelevo = robotAMR_01;
        }
        else if ((robotSaliente == robotAMR_01 || robotSaliente == robotAMR_02) &&
                 robotAMR_03 != null && robotAMR_03 != robotSaliente &&
                 robotAMR_03.gameObject.activeInHierarchy &&
                 robotAMR_03.EsRecuperableEnTurno &&
                 robotAMR_03.estadoActual == RobotAMR.EstadoRobot.Inactivo &&
                 AutorizarDespliegueEmergenciaAMR03($"Relevo 24/7 (<20% SoC) de {robotSaliente.idRobot} sin otro titular libre y sano"))
        {
            robotRelevo = robotAMR_03;
            DashboardUI.Instance?.ConfigurarEstadoSoporteAMR03(true, "<color=#FACC15>EN RELEVO ACTIVO</color>");
        }

        bool tieneCarga = robotSaliente != null && (robotSaliente.TieneCargaFisica || robotSaliente.estadoPreInterrupcionBateria == RobotAMR.EstadoRobot.Transportando);

        if (tieneCarga)
        {
            // Caso B: El AMR YA tiene el pallet encima -> Reanudar para terminar entrega y diferir recarga
            robotSaliente.ReanudarTrasRelevoDiferido();
            DashboardUI.Instance?.RegistrarLog($"<color=#38BDF8>[RELEVO 24/7]:</color> {robotSaliente.idRobot} transportando estiba. Completará entrega en muelle antes de acoplarse al Pad.");

            // Desplegar inmediatamente la unidad de soporte libre para el siguiente pedido de la cola WMS
            if (robotRelevo != null)
            {
                DirectorCinematico.Instance?.RelevarRobotActivo(robotRelevo);
                DirectorCinematico.Instance?.LiberarFocoIncidente(robotRelevo);
                relevo24_7Activo = (robotRelevo == robotAMR_02);
                robotEjecutor = robotRelevo;
                DespacharColaDisponible(robotRelevo);
            }
            else
            {
                DirectorCinematico.Instance?.LiberarFocoIncidente(robotSaliente);
            }
        }
        else
        {
            // Caso A: El AMR aún NO tiene pallet físico encima -> Desviar inmediatamente a recargar
            Pedido pedidoInterrumpido = robotSaliente != null ? robotSaliente.PedidoActual : null;

            if (robotRelevo != null)
            {
                DirectorCinematico.Instance?.RelevarRobotActivo(robotRelevo);
                DirectorCinematico.Instance?.LiberarFocoIncidente(robotRelevo);
                relevo24_7Activo = (robotRelevo == robotAMR_02);
                robotEjecutor = robotRelevo;

                if (robotSaliente != null && robotSaliente != robotRelevo)
                {
                    robotSaliente.enPausaPreventivaBateria20 = false;
                    Vector3 destinoPad = ObtenerPosicionPadPorUnidad(robotSaliente);
                    robotSaliente.EnviarACargaInductiva(destinoPad);
                }

                Pedido pedidoPendiente = pedidoInterrumpido;
                if (pedidoPendiente == null && plantillaPedidosFisicos != null && plantillaPedidosFisicos.Count > 0)
                {
                    pedidoPendiente = plantillaPedidosFisicos[Mathf.Abs(indicePedidoActual) % plantillaPedidosFisicos.Count];
                    indicePedidoActual++;
                }

                if (pedidoPendiente != null)
                {
                    DespacharPedidoEspecificoARobot(robotRelevo, pedidoPendiente);
                }
            }
            else if (robotSaliente != null)
            {
                // Sin soporte disponible: los AMRs restantes continúan operando bajo el 20% en modo continuidad
                if (!admisionNuevosPedidosBloqueada)
                {
                    ActivarBloqueoAdmisionNuevosPedidos($"Sin unidad de soporte libre durante alerta <20% de {robotSaliente.idRobot}");
                }
                robotSaliente.EjecutarOverride();
                DirectorCinematico.Instance?.LiberarFocoIncidente(robotSaliente);
                DashboardUI.Instance?.RegistrarLog($"<color=#F59E0B>[MODO CONTINUIDAD — SIN SOPORTE]:</color> No hay relevo libre. {robotSaliente.idRobot} continúa misión por debajo del 20% (hasta escalón 6%/3%).");
            }
            else
            {
                DirectorCinematico.Instance?.LiberarFocoIncidente(null);
            }
        }

        amrEnAlertaBateria20 = null;

        string idSaliente = robotSaliente != null ? robotSaliente.idRobot : "AMR";
        string idRelevo = robotRelevo != null ? robotRelevo.idRobot : "SOPORTE";
        string mensajeRelevo = $"[RELEVO 24/7]: Gestión completada para {idSaliente}. {idRelevo} activo en cola WMS.";
        DashboardUI.Instance?.RegistrarLog($"<color=#38BDF8><b>{mensajeRelevo}</b></color>");
        Debug.Log($"<color=cyan>{mensajeRelevo}</color>");
    }

    public void SimularAlertaBateria20()
    {
        if (!turnoIniciado) return;

        RobotAMR objetivo = BuscarAMRActivoOPisoParaSimulacion(soloEnMovimiento: false);
        if (objetivo == null)
        {
            DashboardUI.Instance?.RegistrarLog("<color=orange>[SIMULACIÓN SCADA <20%]:</color> No hay AMRs disponibles en escena.");
            return;
        }

        amrEnAlertaBateria20 = objetivo;
        objetivo.InducirInterrupcionPreventivaBateria(20.8f);
        robotEjecutor = objetivo;
        DirectorCinematico.Instance?.EnfocarIncidenteCritico(objetivo.transform);
        DashboardUI.Instance?.RegistrarLog($"<color=red>[SIMULACIÓN SCADA <20%]:</color> Descarga preventiva inducida en {objetivo.idRobot} (20.8% SoC). Evaluando Override vs. Relevo 24/7.");
        DashboardUI.Instance?.MostrarEmergencia(true, 18.9f, 3.2f);
    }

    public void SimularAlertaCritica6()
    {
        if (!turnoIniciado) return;
        if (operacionDetenidaPorSeguridad || turnoEnFaseCritica)
        {
            DashboardUI.Instance?.RegistrarLog("<color=#EF4444>[FASE CRÍTICA]:</color> Turno detenido por seguridad. Simulación de escalón 6% bloqueada.");
            return;
        }

        RobotAMR objetivo = BuscarAMRActivoOPisoParaSimulacion(soloEnMovimiento: true, preferirEnCorredor: true);
        if (objetivo == null)
        {
            DashboardUI.Instance?.RegistrarLog("<color=orange>[SIMULACIÓN SCADA <=6%]:</color> No hay AMRs operativos disponibles en escena.");
            return;
        }

        objetivo.bateriaActual = 5.4f;
        objetivo.escalon6Evaluado = false;
        DashboardUI.Instance?.ActualizarBateria(objetivo.idRobot, objetivo.bateriaActual / 100f, objetivo.estadoActual);
        ProcesarEscalonCritico6(objetivo);
    }

    public void ProcesarEscalonCritico6(RobotAMR objetivo)
    {
        if (objetivo == null || !objetivo.EsRecuperableEnTurno || objetivo.estadoActual == RobotAMR.EstadoRobot.Apagado)
        {
            return;
        }

        bool viable = objetivo.EvaluarYActuarEscalon6(out string diagnostico);
        if (viable)
        {
            DashboardUI.Instance?.RegistrarLog($"<color=#F59E0B><b>[ESCALÓN 6% BMS - {objetivo.idRobot}]:</b></color> {diagnostico}");
            DashboardUI.Instance?.MostrarPopUpEjecutivoSLA($"<color=#F59E0B>ESCALÓN 6% ({objetivo.idRobot})</color>", diagnostico, 4.0f);
            DashboardUI.Instance?.DestellarAlertaUnidad(objetivo.idRobot, false);
            if ((objetivo == robotAMR_01 || objetivo == robotAMR_02) && !operacionDetenidaPorSeguridad && !turnoEnFaseCritica)
            {
                AutorizarDespliegueEmergenciaAMR03($"Retiro forzado Escalón 6% de {objetivo.idRobot}");
            }
            if (!objetivo.TieneCargaFisica && !operacionDetenidaPorSeguridad && !turnoEnFaseCritica && palletsEnColaWMS > 0)
            {
                DespacharColaDisponible();
            }
        }
        else
        {
            DashboardUI.Instance?.RegistrarLog($"<color=#EF4444><b>[ESCALÓN 6% -> CORTE 3% ({objetivo.idRobot})]:</b></color> {diagnostico}");
            EjecutarColapsoYRescateInmediato(objetivo);
        }
    }

    public void SimularColapsoBateria3()
    {
        if (!turnoIniciado) return;
        if (operacionDetenidaPorSeguridad || turnoEnFaseCritica)
        {
            DashboardUI.Instance?.RegistrarLog("<color=#EF4444>[FASE CRÍTICA]:</color> Turno detenido por seguridad. Despachos bloqueados.");
            return;
        }

        RobotAMR objetivo = BuscarAMRActivoOPisoParaSimulacion(soloEnMovimiento: true, preferirEnCorredor: true);
        if (objetivo == null)
        {
            DashboardUI.Instance?.RegistrarLog("<color=orange>[SIMULACIÓN SCADA <=3%]:</color> No hay AMRs disponibles en escena.");
            return;
        }

        EjecutarColapsoYRescateInmediato(objetivo);
    }

    public void SimularFallaHardwareAMR()
    {
        if (!turnoIniciado) return;
        if (operacionDetenidaPorSeguridad || turnoEnFaseCritica)
        {
            DashboardUI.Instance?.RegistrarLog("<color=#EF4444>[FASE CRÍTICA]:</color> Turno detenido por seguridad.");
            return;
        }

        RobotAMR objetivo = BuscarAMRActivoOPisoParaSimulacion(soloEnMovimiento: false, preferirEnCorredor: true);
        if (objetivo == null)
        {
            DashboardUI.Instance?.RegistrarLog("<color=orange>[SIMULACIÓN SCADA HW]:</color> No hay AMRs recuperables disponibles en escena.");
            return;
        }

        ReportarFallaHardwareAMR(objetivo);
    }

    public void ReportarFallaHardwareAMR(RobotAMR objetivo)
    {
        if (objetivo == null || objetivo.estadoActual == RobotAMR.EstadoRobot.FueraDeServicio_Danado) return;

        bool enZonaCamion = objetivo.EstaEnZonaCamionORampa();
        int camionAfectado = enZonaCamion ? DeterminarNumeroCamionPorAMR(objetivo) : 0;

        Pedido pedidoHuerfano = objetivo.ForzarFallaHardwareIrrecuperable(out RobotAMR.PalletEnPasillo palletDepositado);
        if (!objetivo.TieneCargaRetenidaEnBahia)
        {
            EncolarCargaDeUnidadCaida(pedidoHuerfano, enZonaCamion ? null : palletDepositado);
        }

        string contextoZona = enZonaCamion
            ? $"dentro de Muelle_Camion_0{camionAfectado} (bahía clausurada; intervención humana requerida)"
            : (objetivo.transform.position.z <= -2.64f
                ? "en pasillo. Desplegando Dron de Mantenimiento hacia Zona Técnica"
                : "en zona de transición; requiere despeje humano");

        string msgHardware = $"[RAMA B - AMR DAÑADO]: {objetivo.idRobot} presenta falla de hardware irrecuperable {contextoZona}.";
        DashboardUI.Instance?.RegistrarLog($"<color=#DC2626><b>{msgHardware}</b></color>");
        DashboardUI.Instance?.MostrarPopUpEjecutivoSLA(
            "<color=#DC2626>AMR DAÑADO — FUERA DE SERVICIO</color>",
            $"{objetivo.idRobot} fuera de servicio durante el turno ({contextoZona}).",
            5.0f
        );

        GestorAudioSCADA.Instance?.ActivarAlarmaSonoraFabrica($"Falla HW de {objetivo.idRobot}" + (enZonaCamion ? $" en Muelle 0{camionAfectado}" : " — retiro a Zona Técnica"));

        if (enZonaCamion)
        {
            IReceptorMuelleM5 tms = ReceptorMuelleM5;
            tms?.ClausurarMuellePorIncidenteAMR(camionAfectado, $"Falla HW de {objetivo.idRobot} en bahía", out _);
            ReevaluarMuellesEnFlotaActiva();
        }

        DirectorCinematico.Instance?.EnfocarIncidenteCritico(objetivo.transform);

        bool bloqueoPrevioHW = admisionNuevosPedidosBloqueada;
        bool paradaActivada = RegistrarIncidenteYEvaluarReincidencia(objetivo, RobotAMR.TipoFallaAMR.FallaHardwareIrrecuperable);
        if (!paradaActivada && !operacionDetenidaPorSeguridad && (objetivo == robotAMR_01 || objetivo == robotAMR_02))
        {
            AutorizarDespliegueEmergenciaAMR03($"Falla hardware irrecuperable en {objetivo.idRobot}");
        }
        RobotAMR relevo = (!paradaActivada && !operacionDetenidaPorSeguridad) ? SeleccionarRelevoParaIncidente(objetivo) : null;
        if (bloqueoPrevioHW && !paradaActivada)
        {
            string idRel = relevo != null ? relevo.idRobot : "flota viva";
            DashboardUI.Instance?.RegistrarFeedbackSupervisor(
                $"[INCIDENTE HW ADICIONAL — {RelojSimuladorTurno.HoraActualFormateada}]: {objetivo.idRobot} fuera de servicio ({contextoZona}). Admisión permanece cerrada; continuidad sostenida con {idRel}.");
        }

        if (!paradaActivada && !operacionDetenidaPorSeguridad)
        {
            if (relevo != null && (colaPalletsEnPasillo.Count > 0 || colaPrioritariaReasignacion.Count > 0 || palletsEnColaWMS > 0))
            {
                StartCoroutine(DespacharRelevoPendienteConHeadway(relevo));
            }
        }

        if (!enZonaCamion && objetivo.transform.position.z <= -2.64f && dronMantenimiento != null)
        {
            Vector3 posSlotTecnico = ObtenerSiguienteSlotZonaTecnica(objetivo);
            StartCoroutine(dronMantenimiento.EjecutarRescateAMRAbortado(
                objetivo,
                posSlotTecnico,
                onRescateCompletado: () =>
                {
                    DashboardUI.Instance?.RegistrarLog($"<color=#EF4444>[TRASLADO ZONA TÉCNICA COMPLETADO]:</color> {objetivo.idRobot} depositado en Zona Técnica de Mantenimiento (Fuera de Servicio).");
                },
                onElevacionCompletada: () =>
                {
                    if (!operacionDetenidaPorSeguridad && !turnoEnFaseCritica)
                    {
                        RobotAMR seguimientoRelevo = (relevo != null && relevo.EsRecuperableEnTurno && relevo.estadoActual != RobotAMR.EstadoRobot.Apagado)
                            ? relevo
                            : (EstaEnMisionActiva(robotAMR_03) ? robotAMR_03 : (EstaEnMisionActiva(robotAMR_02) ? robotAMR_02 : null));
                        DirectorCinematico.Instance?.LiberarFocoIncidente(seguimientoRelevo);
                    }
                },
                esTrasladoZonaTecnica: true
            ));
        }
        else if (!operacionDetenidaPorSeguridad && !turnoEnFaseCritica)
        {
            DirectorCinematico.Instance?.LiberarFocoIncidente(relevo);
        }
    }

    public void FinalizarEntregaYEjecutarColapsoBMS(RobotAMR objetivo)
    {
        palletsEnColaWMS = Mathf.Max(0, palletsEnColaWMS - 1);
        palletsCompletadosTurno++;
        FindFirstObjectByType<GeneradorTablaManifiesto>(FindObjectsInactive.Include)?.ActualizarResumenColaEnVivo(palletsEnColaWMS);
        EjecutarColapsoYRescateInmediato(objetivo);
    }

    public void NotificarRetiroACargaPostEntrega(RobotAMR robotRetirado)
    {
        if (!turnoCerrado && !operacionDetenidaPorSeguridad && !turnoEnFaseCritica && palletsEnColaWMS > 0)
        {
            DespacharColaDisponible();
        }
        else if (palletsEnColaWMS == 0 && ContarMisionesEnVuelo() == 0)
        {
            flotaEscaladaDual = false;
            if (ModoEmergenciaAMR03Activo && !TieneContingenciaTitularActiva())
            {
                RevocarEmergenciaYReplegarAMR03("Cola WMS completada sin contingencia titular activa");
            }
            DashboardUI.Instance?.ConfigurarReservaAMR02(false);
            DashboardUI.Instance?.ConfigurarEstadoSoporteAMR03(false);
            DashboardUI.Instance?.RegistrarLog("<color=green>[WMS]:</color> Cola WMS completada. Unidades en espera de nuevas órdenes ERP.");
            EvaluarCierreTurnoSiCorresponde();
        }
    }

    public void ReencolarPedidoPorRetiroPreventivo(Pedido pedido)
    {
        if (pedido == null) return;
        colaPrioritariaReasignacion.Add(pedido);
        palletsEnColaWMS = Mathf.Max(palletsEnColaWMS, 1);
    }

    public void ReencolarPalletEnPasilloPorRetiro(RobotAMR.PalletEnPasillo paquete)
    {
        if (paquete == null || paquete.pedido == null) return;
        colaPalletsEnPasillo.Enqueue(paquete);
        palletsEnColaWMS = Mathf.Max(palletsEnColaWMS, 1);
    }

    private void EncolarCargaDeUnidadCaida(Pedido pedidoHuerfano, RobotAMR.PalletEnPasillo palletDepositado)
    {
        if (palletDepositado != null && palletDepositado.palletGO != null && palletDepositado.pedido != null)
        {
            colaPalletsEnPasillo.Enqueue(palletDepositado);
            palletsEnColaWMS = Mathf.Max(palletsEnColaWMS, 1);
        }
        else if (pedidoHuerfano != null)
        {
            colaPrioritariaReasignacion.Add(pedidoHuerfano);
            palletsEnColaWMS = Mathf.Max(palletsEnColaWMS, 1);
        }
    }

    private RobotAMR SeleccionarRelevoParaIncidente(RobotAMR objetivo)
    {
        if (PuedeOperarAMR03EnPista() && robotAMR_03 != objetivo && robotAMR_03.estadoActual == RobotAMR.EstadoRobot.Inactivo)
        {
            DashboardUI.Instance?.ConfigurarEstadoSoporteAMR03(true, "<color=#FACC15>EN RELEVO ACTIVO</color>");
            return robotAMR_03;
        }

        RobotAMR candidato = SeleccionarSiguienteRobotLibre(null);
        if (candidato != null && candidato != objetivo)
        {
            if (candidato == robotAMR_03)
            {
                DashboardUI.Instance?.ConfigurarEstadoSoporteAMR03(true, "<color=#FACC15>EN RELEVO ACTIVO</color>");
            }
            return candidato;
        }
        return null;
    }

    public bool HayUnidadEnBancaReserva()
    {
        return (robotAMR_01 != null && robotAMR_01.EnReservaBanca) ||
               (robotAMR_02 != null && robotAMR_02.EnReservaBanca) ||
               (robotAMR_03 != null && robotAMR_03.EnReservaBanca);
    }

    private void RefrescarEstadoFlotaEnDashboard()
    {
        if (DashboardUI.Instance == null) return;

        ObtenerEstadoFlotaReal(out int _, out bool tieneSoporteDedicado);

        bool bench01 = robotAMR_01 != null && robotAMR_01.EnReservaBanca;
        bool bench02 = robotAMR_02 != null && (robotAMR_02.EnReservaBanca || (!flotaEscaladaDual && !relevo24_7Activo && tieneSoporteDedicado));
        bool bench03 = robotAMR_03 != null && (robotAMR_03.EnReservaBanca || !PuedeOperarAMR03EnPista());

        DashboardUI.Instance.ConfigurarEstadoBancaUnidad("AMR-01", bench01);
        DashboardUI.Instance.ConfigurarEstadoBancaUnidad("AMR-02", bench02);
        DashboardUI.Instance.ConfigurarEstadoBancaUnidad("AMR-03", bench03);

        DashboardUI.Instance.ConfigurarReservaAMR02(bench02);
        if (PuedeOperarAMR03EnPista())
        {
            DashboardUI.Instance.ConfigurarEstadoSoporteAMR03(true, "<color=#FACC15>EN RELEVO ACTIVO</color>");
        }
        else if (flotaEscaladaDual)
        {
            DashboardUI.Instance.ConfigurarEstadoSoporteAMR03(tieneSoporteDedicado, "<color=#38BDF8>SOPORTE / RELEVO 24/7 (80% SoC)</color>");
        }
        else
        {
            DashboardUI.Instance.ConfigurarEstadoSoporteAMR03(false);
        }
    }

    public bool TieneFlotaAsignadaEnEscena()
    {
        return robotAMR_01 != null || robotAMR_02 != null || robotAMR_03 != null;
    }

    public int ContarAMRsRecuperablesEnTurno()
    {
        if (!TieneFlotaAsignadaEnEscena()) return 3;

        RobotAMR[] flota = new RobotAMR[] { robotAMR_01, robotAMR_02, robotAMR_03 };
        int recuperables = 0;
        for (int i = 0; i < flota.Length; i++)
        {
            RobotAMR r = flota[i];
            if (r == null || !r.gameObject.activeInHierarchy) continue;
            bool varadoEnCamion = r.estadoActual == RobotAMR.EstadoRobot.Apagado && r.EstaEnZonaCamionORampa();
            if (r.EsRecuperableEnTurno && !varadoEnCamion)
            {
                recuperables++;
            }
        }
        return recuperables;
    }

    public int ContarAMRsOperativosInmediatos()
    {
        if (!TieneFlotaAsignadaEnEscena()) return 3;

        RobotAMR[] flota = new RobotAMR[] { robotAMR_01, robotAMR_02, robotAMR_03 };
        int operativos = 0;
        for (int i = 0; i < flota.Length; i++)
        {
            RobotAMR r = flota[i];
            if (r == null || !r.gameObject.activeInHierarchy) continue;
            if (r.EsRecuperableEnTurno && r.estadoActual != RobotAMR.EstadoRobot.Apagado)
            {
                operativos++;
            }
        }
        return operativos;
    }

    private int ContarFlotaTotalConfigurada()
    {
        if (!TieneFlotaAsignadaEnEscena()) return 3;
        int total = 0;
        if (robotAMR_01 != null && robotAMR_01.gameObject.activeInHierarchy) total++;
        if (robotAMR_02 != null && robotAMR_02.gameObject.activeInHierarchy) total++;
        if (robotAMR_03 != null && robotAMR_03.gameObject.activeInHierarchy) total++;
        return Mathf.Max(1, total);
    }

    public void ObtenerEstadoFlotaReal(out int amrsOperativosPiso, out bool tieneSoporteDedicadoDisponible)
    {
        if (!TieneFlotaAsignadaEnEscena())
        {
            amrsOperativosPiso = 2;
            tieneSoporteDedicadoDisponible = true;
            return;
        }

        int recuperables = ContarAMRsRecuperablesEnTurno();
        int operativosInmediatos = ContarAMRsOperativosInmediatos();
        amrsOperativosPiso = Mathf.Clamp(recuperables, 0, 2);
        tieneSoporteDedicadoDisponible = robotAMR_03 != null &&
                                         robotAMR_03.gameObject.activeInHierarchy &&
                                         robotAMR_03.EsRecuperableEnTurno &&
                                         recuperables >= 3 &&
                                         operativosInmediatos >= 3;
    }

    public bool HayUnidadSoporteDisponible()
    {
        if (!TieneFlotaAsignadaEnEscena()) return true;

        int recuperables = ContarAMRsRecuperablesEnTurno();
        int operativosInmediatos = ContarAMRsOperativosInmediatos();

        if (flotaEscaladaDual)
        {
            return recuperables >= 3 && operativosInmediatos >= 3 &&
                   robotAMR_03 != null && robotAMR_03.gameObject.activeInHierarchy &&
                   robotAMR_03.EsRecuperableEnTurno && robotAMR_03.estadoActual != RobotAMR.EstadoRobot.Apagado;
        }

        if (recuperables < 2) return false;

        if (TotalIncidentesCriticosTurno > 0 && operativosInmediatos <= ObtenerCuposMaximosPiso())
        {
            return false;
        }

        return true;
    }

    private int ContarAMRsOperativosDisponibles()
    {
        return ContarAMRsOperativosInmediatos();
    }

    public void ActivarBloqueoAdmisionNuevosPedidos(string motivo)
    {
        motivoBloqueoAdmision = string.IsNullOrEmpty(motivo)
            ? "Unidad de soporte/reserva perdida o flota degradada en el turno"
            : motivo;
        bool flancoNuevo = !admisionNuevosPedidosBloqueada;
        admisionNuevosPedidosBloqueada = true;

        int recuperables = ContarAMRsRecuperablesEnTurno();
        int totalFlota = ContarFlotaTotalConfigurada();
        string horaActualTexto = RelojSimuladorTurno.HoraActualFormateada;
        DashboardUI.Instance?.ActualizarBannerTurno($"<b><color=#F59E0B>MODO CONTINUIDAD ({recuperables}/{totalFlota} AMRs | {horaActualTexto}):</color> ADMISIÓN NUEVOS PEDIDOS BLOQUEADA — DRENANDO COLA ACTIVA</b>");

        if (flancoNuevo)
        {
            string avisoBuzon = $"[BLOQUEO DE ADMISIÓN NUEVOS PEDIDOS — {horaActualTexto} (Restan {RelojSimuladorTurno.TiempoRestanteFormateado} hasta {RelojSimuladorTurno.HoraCierreTurnoTexto})]: {motivoBloqueoAdmision}. El turno continúa con {recuperables} unidad(es) para completar la cola ya asignada.";
            DashboardUI.Instance?.RegistrarLog($"<color=#F59E0B><b>{avisoBuzon}</b></color>");
            DashboardUI.Instance?.RegistrarFeedbackSupervisor(avisoBuzon);
        }

        NotificarCambioEstadoAdmisionJSON();
    }

    public bool RegistrarIncidenteYEvaluarReincidencia(RobotAMR unidadAfectada, RobotAMR.TipoFallaAMR tipoIncidente)
    {
        if (tipoIncidente == RobotAMR.TipoFallaAMR.DescargaCritica3)
        {
            contadorDescargasCriticasTurno++;
        }
        else if (tipoIncidente == RobotAMR.TipoFallaAMR.FallaHardwareIrrecuperable)
        {
            contadorFallasHardwareTurno++;
        }

        int recuperablesRestantes = ContarAMRsRecuperablesEnTurno();
        int operativosRestantes = ContarAMRsOperativosInmediatos();
        string idUnidad = unidadAfectada != null ? unidadAfectada.idRobot : "AMR";

        // Cierre total del turno SOLO cuando 0 AMRs quedan operativos o recuperables
        if (TotalIncidentesCriticosTurno > 0 && recuperablesRestantes == 0)
        {
            string motivo = $"Cero unidades AMR operativas o recuperables tras incidente en {idUnidad} ({contadorDescargasCriticasTurno} descargas / {contadorFallasHardwareTurno} fallas HW).";
            ActivarFaseCriticaYDetenerOperacion(unidadAfectada, motivo);
            return true;
        }

        // Ley de Continuidad: con >= 1 AMR recuperable u operativo, nunca se detiene el turno activo;
        // si se pierde el soporte o la flota queda degradada, se bloquea únicamente la admisión de nuevos pedidos.
        if (contadorFallasHardwareTurno > 0 || !HayUnidadSoporteDisponible())
        {
            string motivoSoporte = contadorFallasHardwareTurno > 0
                ? $"Flota degradada tras falla HW de {idUnidad} ({recuperablesRestantes} unidad(es) recuperables, {operativosRestantes} operativas en pista)"
                : $"Pérdida de unidad de soporte/reserva tras incidente en {idUnidad} ({operativosRestantes} unidad(es) operativas inmediatas)";
            ActivarBloqueoAdmisionNuevosPedidos(motivoSoporte);
        }
        else
        {
            DashboardUI.Instance?.RegistrarLog($"<color=#38BDF8>[CONTINUIDAD OPERATIVA]:</color> Incidente en {idUnidad} contenido con unidad de soporte activa ({operativosRestantes} AMRs operativos). Cola WMS continúa.");
        }

        return false;
    }

    public void ActivarFaseCriticaYDetenerOperacion(RobotAMR unidadDisparadora, string motivo)
    {
        turnoEnFaseCritica = true;
        operacionDetenidaPorSeguridad = true;
        admisionNuevosPedidosBloqueada = true;
        motivoFaseCritica = !string.IsNullOrEmpty(motivo) ? motivo : "Cero unidades AMR operativas o recuperables en el turno.";
        motivoBloqueoAdmision = motivoFaseCritica;

        if (rutinaHeadwayDespacho != null)
        {
            StopCoroutine(rutinaHeadwayDespacho);
            rutinaHeadwayDespacho = null;
        }

        RobotAMR[] flota = new RobotAMR[] { robotAMR_01, robotAMR_02, robotAMR_03 };
        for (int i = 0; i < flota.Length; i++)
        {
            if (flota[i] != null && flota[i] != unidadDisparadora)
            {
                flota[i].DetenerPorParadaSeguridadTurno();
            }
        }

        string msgCritico = $"[CIERRE TOTAL DE TURNO — 0 AMRs OPERATIVOS]: {motivoFaseCritica} Despachos detenidos.";
        DashboardUI.Instance?.RegistrarLog($"<color=#EF4444><b>{msgCritico}</b></color>");
        GestorAudioSCADA.Instance?.ActivarAlarmaSonoraFabrica(msgCritico);
        DashboardUI.Instance?.MostrarAlertaFaseCriticaSupervisor(motivoFaseCritica, contadorDescargasCriticasTurno, contadorFallasHardwareTurno);
        CerrarTurnoPorEVE(motivoFaseCritica, mantenerModalFaseCritica: true);
    }

    public bool SolicitarAutorizacionReincorporacion(RobotAMR amr)
    {
        if (amr == null) return false;

        if (!amr.EsRecuperableEnTurno)
        {
            DashboardUI.Instance?.RegistrarLog($"<color=#DC2626>[EVE REINCORPORACIÓN DENEGADA]:</color> {amr.idRobot} presenta falla de hardware irrecuperable y permanece fuera de servicio.");
            return false;
        }

        if (operacionDetenidaPorSeguridad || turnoEnFaseCritica)
        {
            DashboardUI.Instance?.RegistrarLog($"<color=#EF4444>[EVE REINCORPORACIÓN BLOQUEADA]:</color> {amr.idRobot} alcanzó 80% SoC, pero el turno está en FASE CRÍTICA. Requiere autorización del supervisor en piso.");
            return false;
        }

        return true;
    }

    public void ConfirmarReincorporacionAPista(RobotAMR amr)
    {
        if (amr == null) return;

        if (amr == robotAMR_03 && (!ModoEmergenciaAMR03Activo || !TieneContingenciaTitularActiva()))
        {
            RevocarEmergenciaYReplegarAMR03("Reincorporación de AMR-03 sin contingencia titular activa");

            if (admisionNuevosPedidosBloqueada && contadorFallasHardwareTurno == 0 && HayUnidadSoporteDisponible())
            {
                admisionNuevosPedidosBloqueada = false;
                motivoBloqueoAdmision = string.Empty;
                DashboardUI.Instance?.ActualizarBannerTurno($"<b><color=#38BDF8>FLOTA RESTABLECIDA ({ContarAMRsRecuperablesEnTurno()}/{ContarFlotaTotalConfigurada()}):</color> EF. OP: {EficienciaOperativaFlotaActiva:F0}% | <color=#F59E0B>LiFePO4</color></b>");
            }

            if (!operacionDetenidaPorSeguridad && !turnoEnFaseCritica && palletsEnColaWMS > 0)
            {
                DespacharColaDisponible(null);
            }

            NotificarCambioEstadoAdmisionJSON();
            return;
        }

        if ((amr == robotAMR_01 || amr == robotAMR_02) && ModoEmergenciaAMR03Activo && !TieneContingenciaTitularActiva())
        {
            RevocarEmergenciaYReplegarAMR03($"Titular {amr.idRobot} recuperado al {amr.bateriaActual:F1}% SoC en Pad Inductivo");
        }

        if (amr == robotAMR_01 && (robotAMR_02 == null || !robotAMR_02.EsRecuperableEnTurno))
        {
            relevo24_7Activo = false;
        }

        string msg = $"<color=#10B981>[EVE AUTORIZACIÓN REINCORPORACIÓN]:</color> {amr.idRobot} recargado al {amr.bateriaActual:F1}% en Pad Inductivo. Autorizado para volver a operar en pista.";
        DashboardUI.Instance?.RegistrarLog(msg);
        Debug.Log(msg);

        if (admisionNuevosPedidosBloqueada && contadorFallasHardwareTurno == 0 && HayUnidadSoporteDisponible())
        {
            admisionNuevosPedidosBloqueada = false;
            motivoBloqueoAdmision = string.Empty;
            DashboardUI.Instance?.ActualizarBannerTurno($"<b><color=#38BDF8>FLOTA RESTABLECIDA ({ContarAMRsRecuperablesEnTurno()}/{ContarFlotaTotalConfigurada()}):</color> EF. OP: {EficienciaOperativaFlotaActiva:F0}% | <color=#F59E0B>LiFePO4</color></b>");
        }

        if (!operacionDetenidaPorSeguridad && !turnoEnFaseCritica && palletsEnColaWMS > 0)
        {
            DespacharColaDisponible(amr);
        }

        NotificarCambioEstadoAdmisionJSON();
    }

    public void EjecutarColapsoYRescateInmediato(RobotAMR objetivo)
    {
        if (objetivo == null || objetivo.estadoActual == RobotAMR.EstadoRobot.Apagado || objetivo.estadoActual == RobotAMR.EstadoRobot.FueraDeServicio_Danado) return;

        bool enZonaCamion = objetivo.EstaEnZonaCamionORampa();
        int camionAfectado = enZonaCamion ? DeterminarNumeroCamionPorAMR(objetivo) : 0;

        Pedido pedidoHuerfano = objetivo.ForzarApagadoCriticoBMS(out RobotAMR.PalletEnPasillo palletDepositado);
        if (!objetivo.TieneCargaRetenidaEnBahia)
        {
            EncolarCargaDeUnidadCaida(pedidoHuerfano, enZonaCamion ? null : palletDepositado);
        }

        string detallePallet = (!enZonaCamion && palletDepositado != null && palletDepositado.palletGO != null)
            ? $" Estiba {(pedidoHuerfano != null ? pedidoHuerfano.id_pallet : string.Empty)} depositada en pasillo para recolección."
            : (enZonaCamion && objetivo.TieneCargaRetenidaEnBahia && pedidoHuerfano != null
                ? $" Estiba {pedidoHuerfano.id_pallet} retenida en bahía clausurada (se registrará como MERMA al despejar)."
                : (enZonaCamion && pedidoHuerfano != null ? $" Pedido {pedidoHuerfano.id_pallet} reencolado sin reingresar a bahía clausurada." : string.Empty));

        string detalleRescate = enZonaCamion
            ? $"Varado en Muelle_Camion_0{camionAfectado} (vuelo dron restringido); bahía clausurada para despeje humano."
            : "Desplegando Dron de Mantenimiento.";

        DashboardUI.Instance?.RegistrarLog($"<color=#EF4444><b>[RAMA A - COLAPSO <=3% BMS]:</b></color> {objetivo.idRobot} apagado ({objetivo.bateriaActual:F1}% SoC).{detallePallet} {detalleRescate}");

        if (enZonaCamion)
        {
            IReceptorMuelleM5 tms = ReceptorMuelleM5;
            tms?.ClausurarMuellePorIncidenteAMR(camionAfectado, $"Descarga <=3% de {objetivo.idRobot} en bahía/rampa", out _);
            ReevaluarMuellesEnFlotaActiva();
            GestorAudioSCADA.Instance?.ActivarAlarmaSonoraFabrica($"AMR {objetivo.idRobot} varado en Muelle 0{camionAfectado} (despeje humano requerido)");
        }
        else
        {
            GestorAudioSCADA.Instance?.ActivarAlarmaSonoraFabrica($"Colapso BMS <=3% de {objetivo.idRobot} en pasillo (pallet liberado y rescate dron)");
        }

        // Bloquea VCam4_Emergencia sobre el AMR colapsado desde el segundo 0 hasta completar izaje vertical
        DirectorCinematico.Instance?.EnfocarIncidenteCritico(objetivo.transform);

        bool bloqueoPrevioBMS = admisionNuevosPedidosBloqueada;
        bool paradaActivada = RegistrarIncidenteYEvaluarReincidencia(objetivo, RobotAMR.TipoFallaAMR.DescargaCritica3);
        if (!paradaActivada && !operacionDetenidaPorSeguridad && (objetivo == robotAMR_01 || objetivo == robotAMR_02))
        {
            AutorizarDespliegueEmergenciaAMR03($"Colapso BMS <=3% en {objetivo.idRobot}");
        }
        RobotAMR relevo = (!paradaActivada && !operacionDetenidaPorSeguridad) ? SeleccionarRelevoParaIncidente(objetivo) : null;
        if (bloqueoPrevioBMS && !paradaActivada)
        {
            string idRel = relevo != null ? relevo.idRobot : "flota viva";
            DashboardUI.Instance?.RegistrarFeedbackSupervisor(
                $"[COLAPSO BMS <=3% — {RelojSimuladorTurno.HoraActualFormateada}]: {objetivo.idRobot} apagado. Admisión permanece cerrada; continuidad sostenida con {idRel}.");
        }

        if (!paradaActivada && !operacionDetenidaPorSeguridad)
        {
            if (relevo != null && (colaPalletsEnPasillo.Count > 0 || colaPrioritariaReasignacion.Count > 0 || palletsEnColaWMS > 0))
            {
                StartCoroutine(DespacharRelevoPendienteConHeadway(relevo));
            }
            else if (palletsEnColaWMS == 0 && ContarMisionesEnVuelo() == 0)
            {
                flotaEscaladaDual = false;
                DashboardUI.Instance?.ConfigurarReservaAMR02(false);
                DashboardUI.Instance?.ConfigurarEstadoSoporteAMR03(false);
                DashboardUI.Instance?.RegistrarLog("<color=green>[WMS]:</color> Cola WMS completada. Unidades en espera de nuevas órdenes ERP.");
                EvaluarCierreTurnoSiCorresponde();
            }
        }

        if (!enZonaCamion && objetivo.transform.position.z <= -2.64f && dronMantenimiento != null)
        {
            Vector3 posPadDestino = ObtenerPosicionPadPorUnidad(objetivo);
            StartCoroutine(dronMantenimiento.EjecutarRescateAMRAbortado(
                objetivo,
                posPadDestino,
                onRescateCompletado: () =>
                {
                    DashboardUI.Instance?.RegistrarLog($"<color=#38BDF8>[RESCATE AÉREO COMPLETADO]:</color> {objetivo.idRobot} acoplado en Pad Inductivo (Recarga inductiva 2h iniciada hasta >=80%).");
                },
                onElevacionCompletada: () =>
                {
                    if (!operacionDetenidaPorSeguridad && !turnoEnFaseCritica)
                    {
                        RobotAMR seguimientoRelevo = (relevo != null && relevo.EsRecuperableEnTurno && relevo.estadoActual != RobotAMR.EstadoRobot.Apagado)
                            ? relevo
                            : (EstaEnMisionActiva(robotAMR_03) ? robotAMR_03 : (EstaEnMisionActiva(robotAMR_02) ? robotAMR_02 : null));
                        DirectorCinematico.Instance?.LiberarFocoIncidente(seguimientoRelevo);
                    }
                },
                esTrasladoZonaTecnica: false
            ));
        }
        else if (!operacionDetenidaPorSeguridad && !turnoEnFaseCritica)
        {
            DirectorCinematico.Instance?.LiberarFocoIncidente(relevo);
        }
    }

    private IEnumerator DespacharRelevoPendienteConHeadway(RobotAMR relevo)
    {
        if (relevo != null && relevo.transform.position.z < RobotAMR.ZUmbralPortico)
        {
            while (turnoIniciado && !turnoCerrado && !SimulacionPausada &&
                   RelojSimuladorTurno.SegundosTranscurridos < tiempoProximoDespachoPermitido)
            {
                yield return null;
            }
        }
        if (!operacionDetenidaPorSeguridad && !turnoEnFaseCritica && relevo != null)
        {
            DespacharColaDisponible(relevo);
        }
    }

    private RobotAMR BuscarAMRActivoOPisoParaSimulacion(bool soloEnMovimiento, bool preferirEnCorredor = false)
    {
        RobotAMR[] candidatos = new RobotAMR[] { robotAMR_01, robotAMR_02, robotAMR_03 };
        if (preferirEnCorredor)
        {
            for (int i = 0; i < candidatos.Length; i++)
            {
                RobotAMR r = candidatos[i];
                if (r == null || !r.EsRecuperableEnTurno) continue;
                if ((r.estadoActual == RobotAMR.EstadoRobot.En_Transito || r.estadoActual == RobotAMR.EstadoRobot.Transportando) &&
                    r.transform.position.z <= -2.64f)
                {
                    return r;
                }
            }
        }

        for (int i = 0; i < candidatos.Length; i++)
        {
            RobotAMR r = candidatos[i];
            if (r == null || !r.EsRecuperableEnTurno) continue;
            if (r.estadoActual == RobotAMR.EstadoRobot.En_Transito || r.estadoActual == RobotAMR.EstadoRobot.Transportando)
            {
                return r;
            }
        }

        if (soloEnMovimiento)
        {
            for (int i = 0; i < candidatos.Length; i++)
            {
                RobotAMR r = candidatos[i];
                if (r != null && r.EsRecuperableEnTurno && r.estadoActual != RobotAMR.EstadoRobot.Apagado && r.estadoActual != RobotAMR.EstadoRobot.Recargando)
                {
                    return r;
                }
            }
        }

        for (int i = 0; i < candidatos.Length; i++)
        {
            RobotAMR r = candidatos[i];
            if (r != null && r.EsRecuperableEnTurno && r.estadoActual == RobotAMR.EstadoRobot.Inactivo)
            {
                return r;
            }
        }

        for (int i = 0; i < candidatos.Length; i++)
        {
            RobotAMR r = candidatos[i];
            if (r != null && r.EsRecuperableEnTurno && r.estadoActual != RobotAMR.EstadoRobot.Apagado)
            {
                return r;
            }
        }

        return null;
    }

    public void ReiniciarPosicionYRielEVE()
    {
        indiceWaypointActual = 0;
        parametroRielActual = 0f;
        parametroRielInicializado = true;
        tiempoUltimaEvaluacionFlujo = -999.0;
        tieneObjetivoFlujoActivo = false;
        enDesplazamientoAcompanamiento = false;
        Vector3 posInicial = (waypoints != null && waypoints.Length > 0 && waypoints[0] != null)
            ? AcotarPosicionAABB(waypoints[0].position)
            : EvaluarPosicionEnPerimetroRiel(0f);
        transform.position = posInicial;
        transform.rotation = Quaternion.identity;
    }

    public static Vector3 AcotarPosicionAABB(Vector3 pos)
    {
        pos.x = Mathf.Clamp(pos.x, LimiteXMin, LimiteXMax);
        pos.y = Mathf.Clamp(pos.y, AltitudMin, AltitudMax);
        pos.z = Mathf.Clamp(pos.z, LimiteZMin, LimiteZMax);
        return pos;
    }

    public static Vector3 EvaluarPosicionEnPerimetroRiel(float parametroPerimetro)
    {
        float s = Mathf.Repeat(parametroPerimetro, PerimetroRielTotal);
        float c1 = LongitudTramoOesteEste;
        float c2 = c1 + LongitudTramoSurNorte;
        float c3 = c2 + LongitudTramoOesteEste;

        if (s < c1)
        {
            return new Vector3(RielXMin, RielAltitudNominal, RielZMax - s);
        }
        if (s < c2)
        {
            return new Vector3(RielXMin + (s - c1), RielAltitudNominal, RielZMin);
        }
        if (s < c3)
        {
            return new Vector3(RielXMax, RielAltitudNominal, RielZMin + (s - c2));
        }
        return new Vector3(RielXMax - (s - c3), RielAltitudNominal, RielZMax);
    }

    public static Vector3 ProyectarPuntoSobrePerimetroRiel(Vector3 puntoObjetivo, out float parametroPerimetro)
    {
        // Tramo 0 (Oeste): X = RielXMin (-26.5), Z de -10.0 a -55.0
        float zProj0 = Mathf.Clamp(puntoObjetivo.z, RielZMin, RielZMax);
        float dx0 = puntoObjetivo.x - RielXMin;
        float dz0 = puntoObjetivo.z - zProj0;
        float distSq0 = dx0 * dx0 + dz0 * dz0;
        float sMejor = RielZMax - zProj0;
        float xMejor = RielXMin;
        float zMejor = zProj0;
        float distSqMejor = distSq0;

        // Tramo 1 (Sur): Z = RielZMin (-55.0), X de -26.5 a 11.0
        float xProj1 = Mathf.Clamp(puntoObjetivo.x, RielXMin, RielXMax);
        float dx1 = puntoObjetivo.x - xProj1;
        float dz1 = puntoObjetivo.z - RielZMin;
        float distSq1 = dx1 * dx1 + dz1 * dz1;
        if (distSq1 < distSqMejor)
        {
            distSqMejor = distSq1;
            xMejor = xProj1;
            zMejor = RielZMin;
            sMejor = LongitudTramoOesteEste + (xProj1 - RielXMin);
        }

        // Tramo 2 (Este): X = RielXMax (+11.0), Z de -55.0 a -10.0
        float zProj2 = Mathf.Clamp(puntoObjetivo.z, RielZMin, RielZMax);
        float dx2 = puntoObjetivo.x - RielXMax;
        float dz2 = puntoObjetivo.z - zProj2;
        float distSq2 = dx2 * dx2 + dz2 * dz2;
        if (distSq2 < distSqMejor)
        {
            distSqMejor = distSq2;
            xMejor = RielXMax;
            zMejor = zProj2;
            sMejor = LongitudTramoOesteEste + LongitudTramoSurNorte + (zProj2 - RielZMin);
        }

        // Tramo 3 (Norte): Z = RielZMax (-10.0), X de +11.0 a -26.5
        float xProj3 = Mathf.Clamp(puntoObjetivo.x, RielXMin, RielXMax);
        float dx3 = puntoObjetivo.x - xProj3;
        float dz3 = puntoObjetivo.z - RielZMax;
        float distSq3 = dx3 * dx3 + dz3 * dz3;
        if (distSq3 < distSqMejor)
        {
            xMejor = xProj3;
            zMejor = RielZMax;
            sMejor = LongitudTramoOesteEste + LongitudTramoSurNorte + LongitudTramoOesteEste + (RielXMax - xProj3);
        }

        parametroPerimetro = Mathf.Repeat(sMejor, PerimetroRielTotal);
        return new Vector3(xMejor, RielAltitudNominal, zMejor);
    }

    public static float CalcularDeltaPerimetroCorto(float sActual, float sObjetivo)
    {
        float delta = Mathf.Repeat(sObjetivo - sActual, PerimetroRielTotal);
        if (delta > PerimetroRielTotal * 0.5f)
        {
            delta -= PerimetroRielTotal;
        }
        return delta;
    }

    private static bool EsAMREnFlujoActivo(RobotAMR amr)
    {
        if (amr == null || !amr.gameObject.activeInHierarchy) return false;
        RobotAMR.EstadoRobot est = amr.estadoActual;
        return est == RobotAMR.EstadoRobot.En_Transito ||
               est == RobotAMR.EstadoRobot.Extrayendo ||
               est == RobotAMR.EstadoRobot.Transportando ||
               est == RobotAMR.EstadoRobot.Entregando;
    }

    public bool ObtenerPuntoInteresOperativo(out Vector3 puntoInteres, bool forzarReevaluacion = false)
    {
        if (!forzarReevaluacion && Application.isPlaying && (RelojSimuladorTurno.SegundosTranscurridos - tiempoUltimaEvaluacionFlujo) < HisteresisObjetivoFlujoSeg)
        {
            puntoInteres = puntoInteresFlujoCache;
            return tieneObjetivoFlujoActivo;
        }

        tiempoUltimaEvaluacionFlujo = RelojSimuladorTurno.SegundosTranscurridos;

        RobotAMR amrFoco = null;
        if (EsAMREnFlujoActivo(robotEjecutor)) amrFoco = robotEjecutor;
        else if (EsAMREnFlujoActivo(robotAMR_01)) amrFoco = robotAMR_01;
        else if (EsAMREnFlujoActivo(robotAMR_02)) amrFoco = robotAMR_02;
        else if (EsAMREnFlujoActivo(robotAMR_03)) amrFoco = robotAMR_03;

        if (amrFoco != null)
        {
            Vector3 foco;
            Transform destino = amrFoco.DestinoActual;
            if ((amrFoco.estadoActual == RobotAMR.EstadoRobot.En_Transito ||
                 amrFoco.estadoActual == RobotAMR.EstadoRobot.Extrayendo) && destino != null)
            {
                foco = Vector3.Lerp(amrFoco.transform.position, destino.position, 0.55f);
            }
            else if (destino != null)
            {
                foco = Vector3.Lerp(amrFoco.transform.position, destino.position, 0.35f);
            }
            else
            {
                foco = amrFoco.transform.position;
            }

            tieneObjetivoFlujoActivo = true;
            puntoInteresFlujoCache = foco;
            ProyectarPuntoSobrePerimetroRiel(foco, out parametroRielObjetivoCache);
        }
        else
        {
            tieneObjetivoFlujoActivo = false;
            enDesplazamientoAcompanamiento = false;
        }

        puntoInteres = puntoInteresFlujoCache;
        return tieneObjetivoFlujoActivo;
    }

    public void ActualizarMovimientoRiel(float dt)
    {
        if (dt <= 0f) return;

        if (!parametroRielInicializado)
        {
            ProyectarPuntoSobrePerimetroRiel(transform.position, out parametroRielActual);
            parametroRielInicializado = true;
        }

        bool flujoActivo = ObtenerPuntoInteresOperativo(out Vector3 focoFlujo);
        Vector3 posAnterior = transform.position;

        if (flujoActivo)
        {
            float deltaS = CalcularDeltaPerimetroCorto(parametroRielActual, parametroRielObjetivoCache);
            float absDelta = Mathf.Abs(deltaS);

            if (!enDesplazamientoAcompanamiento && absDelta >= ZonaMuertaRielMetros)
            {
                enDesplazamientoAcompanamiento = true;
            }
            else if (enDesplazamientoAcompanamiento && absDelta <= 0.35f)
            {
                enDesplazamientoAcompanamiento = false;
            }

            if (enDesplazamientoAcompanamiento)
            {
                float paso = Mathf.Min(absDelta, velocidadVuelo * dt);
                parametroRielActual = Mathf.Repeat(parametroRielActual + Mathf.Sign(deltaS) * paso, PerimetroRielTotal);
            }
        }
        else
        {
            parametroRielActual = Mathf.Repeat(parametroRielActual + velocidadVuelo * dt, PerimetroRielTotal);
        }

        // Vuelo matemático determinista sobre riel limpio y acotado por AABB industrial (Zero-Physics)
        Vector3 posRiel = AcotarPosicionAABB(EvaluarPosicionEnPerimetroRiel(parametroRielActual));
        transform.position = posRiel;

        if (parametroRielActual < LongitudTramoOesteEste) indiceWaypointActual = 1;
        else if (parametroRielActual < LongitudTramoOesteEste + LongitudTramoSurNorte) indiceWaypointActual = 2;
        else if (parametroRielActual < 2f * LongitudTramoOesteEste + LongitudTramoSurNorte) indiceWaypointActual = 3;
        else indiceWaypointActual = 0;

        Vector3 dirPlana = posRiel - posAnterior;
        dirPlana.y = 0f;
        if (dirPlana.sqrMagnitude > 0.00001f)
        {
            Quaternion rotacionObjetivo = Quaternion.LookRotation(dirPlana.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, rotacionObjetivo, Mathf.Clamp01(dt * 3f));
        }
        else if (flujoActivo)
        {
            Vector3 haciaFoco = focoFlujo - posRiel;
            haciaFoco.y = 0f;
            if (haciaFoco.sqrMagnitude > 0.01f)
            {
                Quaternion rotacionObjetivo = Quaternion.LookRotation(haciaFoco.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, rotacionObjetivo, Mathf.Clamp01(dt * 3f));
            }
        }
    }

    void MoverPorWaypoints()
    {
        ActualizarMovimientoRiel(Time.deltaTime);
    }

    public void InyectarObstaculoPasilloISO()
    {
        if (!turnoIniciado) return;

        if (obstaculoPasilloISO == null)
        {
            Debug.LogWarning("[EVE]: Referencia obstaculoPasilloISO no asignada para el Stress Test.");
            return;
        }

        if ((dronMantenimiento != null && dronMantenimiento.ocupado) || despachandoDespejeISO)
        {
            DashboardUI.Instance?.RegistrarLog("<color=#F59E0B>[STRESS TEST ISO]:</color> Maniobra de despeje aéreo en curso. Espere a que Dron_Mantenimiento finalice.");
            return;
        }

        RobotAMR amrEnfocadoVCam3 = ObtenerAMREnfocadoEnVCam3();
        if (EstaEnZonaCamionRestringida(amrEnfocadoVCam3))
        {
            EjecutarProtocoloInspeccionHumanaMuelle(amrEnfocadoVCam3);
            return;
        }

        RobotAMR amrObjetivo = ResolverAMRObjetivoObstaculo(out Vector3 posObstaculo, out Vector3 _);
        if (amrObjetivo == null)
        {
            RobotAMR amrEnMuelle = ObtenerAMREnZonaCamionRestringida();
            if (amrEnMuelle != null)
            {
                EjecutarProtocoloInspeccionHumanaMuelle(amrEnMuelle);
                return;
            }

            string msgProtegido = "Zona de muelle o maniobra protegida — espere a que un AMR circule por el corredor principal.";
            DashboardUI.Instance?.RegistrarLog($"<color=#F59E0B>[STRESS TEST ISO]:</color> {msgProtegido}");
            DashboardUI.Instance?.MostrarPopUpEjecutivoSLA("<color=#F59E0B>ZONA PROTEGIDA ISO</color>", msgProtegido, 3.5f);
            return;
        }

        obstaculoPasilloISO.transform.SetParent(null, true);
        Collider col = obstaculoPasilloISO.GetComponent<Collider>();
        if (col != null) col.enabled = true;

        obstaculoPasilloISO.transform.position = posObstaculo;
        obstaculoPasilloISO.transform.rotation = Quaternion.identity;
        obstaculoPasilloISO.SetActive(true);

        DashboardUI.Instance?.RegistrarLog($"<color=#F59E0B>[STRESS TEST]:</color> Obstaculo imprevisto detectado frente a {amrObjetivo.idRobot} en corredor principal ({posObstaculo.x:F1}, {posObstaculo.z:F1}).");
    }

    private RobotAMR ObtenerAMREnfocadoEnVCam3()
    {
        if (DirectorCinematico.Instance != null)
        {
            return DirectorCinematico.Instance.ObtenerAMREnfocadoActual();
        }
        return null;
    }

    private static bool EstaEnZonaCamionRestringida(RobotAMR amr)
    {
        if (amr == null || !amr.gameObject.activeInHierarchy) return false;
        bool enMisionMuelle = amr.estadoActual == RobotAMR.EstadoRobot.En_Transito ||
                              amr.estadoActual == RobotAMR.EstadoRobot.Transportando ||
                              amr.estadoActual == RobotAMR.EstadoRobot.Entregando;
        if (!enMisionMuelle) return false;

        Vector3 dirFrente = amr.transform.forward.sqrMagnitude > 0.001f ? amr.transform.forward.normalized : Vector3.forward;
        Vector3 posCandidata = amr.transform.position + dirFrente * 3.10f;
        return amr.transform.position.z > -3.50f || posCandidata.z > -3.50f;
    }

    private RobotAMR ObtenerAMREnZonaCamionRestringida()
    {
        RobotAMR amrFoco = ObtenerAMREnfocadoEnVCam3();
        if (EstaEnZonaCamionRestringida(amrFoco)) return amrFoco;

        RobotAMR[] candidatos = new RobotAMR[] { robotEjecutor, robotAMR_01, robotAMR_02, robotAMR_03 };
        for (int i = 0; i < candidatos.Length; i++)
        {
            if (EstaEnZonaCamionRestringida(candidatos[i]))
            {
                return candidatos[i];
            }
        }
        return null;
    }

    private static int DeterminarNumeroCamionPorAMR(RobotAMR amr)
    {
        if (amr != null && amr.transform.position.x > 14.0f)
        {
            float x = amr.transform.position.x;
            float d1 = Mathf.Abs(x - 22.68f);
            float d2 = Mathf.Abs(x - 37.00f);
            float d3 = Mathf.Abs(x - 51.60f);

            if (d1 <= d2 && d1 <= d3) return 1;
            if (d2 <= d3) return 2;
            return 3;
        }

        return Mathf.Clamp(amr != null ? amr.numCamionAsignado : 1, 1, 3);
    }

    public void ReevaluarMuellesEnFlotaActiva()
    {
        RobotAMR[] flota = new RobotAMR[] { robotAMR_01, robotAMR_02, robotAMR_03 };
        for (int i = 0; i < flota.Length; i++)
        {
            if (flota[i] != null && flota[i].gameObject.activeInHierarchy)
            {
                flota[i].ReevaluarMuelleDestinoSiClausurado();
            }
        }
    }

    public bool ConfirmarDespejeHumanoMuelleDesdeHUD(int numeroCamion = 0)
    {
        IReceptorMuelleM5 tms = ReceptorMuelleM5;
        if (tms == null) return false;

        int camionObjetivo = numeroCamion;
        if (camionObjetivo <= 0)
        {
            tms.TieneAlgunMuelleClausuradoOEnInspeccion(out camionObjetivo);
        }
        if (camionObjetivo < 1 || camionObjetivo > 3) return false;

        bool despejado = tms.ConfirmarDespejeHumanoMuelle(camionObjetivo);
        if (!despejado) return false;

        RobotAMR[] flota = new RobotAMR[] { robotAMR_01, robotAMR_02, robotAMR_03 };
        for (int i = 0; i < flota.Length; i++)
        {
            RobotAMR r = flota[i];
            if (r == null || !r.gameObject.activeInHierarchy) continue;
            if (!r.EstaEnZonaCamionORampa()) continue;
            if (DeterminarNumeroCamionPorAMR(r) != camionObjetivo) continue;

            Pedido pedidoRetenido = r.ConsumirCargaRetenidaEnBahia();
            if (pedidoRetenido != null)
            {
                RegistrarSlotComoMerma(pedidoRetenido, $"Carga retenida retirada durante despeje humano en Muelle_Camion_0{camionObjetivo}");
                palletsEnColaWMS = Mathf.Max(0, palletsEnColaWMS - 1);
                FindFirstObjectByType<GeneradorTablaManifiesto>(FindObjectsInactive.Include)?.ActualizarResumenColaEnVivo(palletsEnColaWMS);
            }
            if (r.estadoActual == RobotAMR.EstadoRobot.FueraDeServicio_Danado)
            {
                Vector3 slotTecnico = ObtenerSiguienteSlotZonaTecnica(r);
                r.FinalizarTrasladoAZonaTecnica(slotTecnico);
                DashboardUI.Instance?.RegistrarLog($"<color=#F59E0B>[DESPEJE MUELLE 0{camionObjetivo}]:</color> Chasis dañado {r.idRobot} trasladado por personal a Zona Técnica.");
            }
            else if (r.estadoActual == RobotAMR.EstadoRobot.Apagado)
            {
                Vector3 pad = ObtenerPosicionPadPorUnidad(r);
                r.FinalizarRescateEnPad(pad);
                DashboardUI.Instance?.RegistrarLog($"<color=#38BDF8>[DESPEJE MUELLE 0{camionObjetivo}]:</color> {r.idRobot} retirado hacia Pad Inductivo para recarga inductiva (2h).");
            }
        }

        if (GestorAudioSCADA.Instance != null && GestorAudioSCADA.Instance.alarmaFabricaActiva &&
            !tms.TieneAlgunMuelleClausuradoOEnInspeccion(out _) && !operacionDetenidaPorSeguridad)
        {
            GestorAudioSCADA.Instance.SilenciarAlarmaFabrica();
        }

        ReevaluarMuellesEnFlotaActiva();
        if (!operacionDetenidaPorSeguridad && !turnoEnFaseCritica && palletsEnColaWMS > 0)
        {
            DespacharColaDisponible();
        }
        return true;
    }

    private void EjecutarProtocoloInspeccionHumanaMuelle(RobotAMR amrEnCamion)
    {
        int camionAfectado = DeterminarNumeroCamionPorAMR(amrEnCamion);
        IReceptorMuelleM5 tms = ReceptorMuelleM5;
        int siguienteCamion = (camionAfectado % 3) + 1;

        if (tms != null)
        {
            tms.ClausurarMuellePorIncidenteAMR(camionAfectado, "Obstrucción / inspección humana obligatoria en bahía", out siguienteCamion);
        }

        ReevaluarMuellesEnFlotaActiva();

        string titulo = "CLAUSURA MUELLE 0" + camionAfectado + " — INTERVENCIÓN HUMANA";
        string detalle = siguienteCamion > 0
            ? $"Zona de camión bloqueada (vuelo dron restringido). Alarma sonora de fábrica activada; pedidos redirigidos a Muelle_Camion_0{siguienteCamion} hasta confirmar despeje humano."
            : "Zona de camión bloqueada y sin otros muelles abiertos. Alarma sonora de fábrica activada hasta confirmación humana en piso.";

        DashboardUI.Instance?.RegistrarLog($"<color=#EF4444><b>[{titulo}]:</b></color> {detalle}");
        DashboardUI.Instance?.MostrarPopUpEjecutivoSLA($"<color=#EF4444>{titulo}</color>", detalle, 5.0f);
        GestorAudioSCADA.Instance?.ActivarAlarmaSonoraFabrica($"Bloqueo en Muelle_Camion_0{camionAfectado} — despeje humano requerido");
        Debug.LogWarning($"[{titulo}] {detalle}");
    }

    public RobotAMR ResolverAMRObjetivoObstaculo(out Vector3 posValida, out Vector3 dirFrente)
    {
        posValida = Vector3.zero;
        dirFrente = Vector3.forward;

        // Prioridad 1: AMR enfocado actualmente en VCam3_AMR_Hombro si está en navegación activa
        RobotAMR amrEnfocado = ObtenerAMREnfocadoEnVCam3();
        if (EsPosicionSpawnObstaculoValida(amrEnfocado, out posValida, out dirFrente))
        {
            return amrEnfocado;
        }

        // Prioridad 2: Primer AMR activo en corredor principal [robotEjecutor, robotAMR_01, robotAMR_02, robotAMR_03]
        RobotAMR[] candidatos = new RobotAMR[] { robotEjecutor, robotAMR_01, robotAMR_02, robotAMR_03 };
        for (int i = 0; i < candidatos.Length; i++)
        {
            RobotAMR candidato = candidatos[i];
            if (EsPosicionSpawnObstaculoValida(candidato, out posValida, out dirFrente))
            {
                return candidato;
            }
        }

        return null;
    }

    public static bool CumpleReglasGeometricasSpawnISO(
        Vector3 posAMR,
        Vector3 dirFrente,
        Vector3 posBaseCarga,
        out Vector3 posCandidata)
    {
        Vector3 dirNorm = dirFrente.sqrMagnitude > 0.001f ? dirFrente.normalized : Vector3.forward;
        posCandidata = posAMR + dirNorm * 3.10f;

        // Regla 1: Rechazar zona de rampas, muelles y tráilers (y sala de carga trasera)
        if (posCandidata.z > -3.50f || posAMR.z > -3.50f || posCandidata.z < RobotAMR.ZUmbralPortico)
        {
            return false;
        }

        // Regla 2: Rechazar proximidad a ASRS_Estante_Heroe y Base_Carga_Principal
        if (posCandidata.x < -16.8f)
        {
            return false;
        }

        float distHorizontalBase = Vector2.Distance(
            new Vector2(posCandidata.x, posCandidata.z),
            new Vector2(posBaseCarga.x, posBaseCarga.z)
        );
        if (distHorizontalBase < 1.80f)
        {
            return false;
        }

        return true;
    }

    private bool EsPosicionSpawnObstaculoValida(RobotAMR amr, out Vector3 posValida, out Vector3 dirFrente)
    {
        posValida = Vector3.zero;
        dirFrente = Vector3.forward;

        if (amr == null || !amr.gameObject.activeInHierarchy) return false;
        if (amr.estadoActual != RobotAMR.EstadoRobot.En_Transito && amr.estadoActual != RobotAMR.EstadoRobot.Transportando)
        {
            return false;
        }

        dirFrente = amr.transform.forward.sqrMagnitude > 0.001f ? amr.transform.forward.normalized : Vector3.forward;
        GameObject baseCargaObj = GameObject.Find("Base_Carga_Principal");
        Vector3 posBaseCarga = baseCargaObj != null ? baseCargaObj.transform.position : new Vector3(-19.50f, 0f, -0.42f);

        if (!CumpleReglasGeometricasSpawnISO(amr.transform.position, dirFrente, posBaseCarga, out Vector3 posCandidata))
        {
            return false;
        }

        // Regla 3: Validación en NavMesh y volumen físico libre (Default | AMR | Pallet)
        if (!NavMesh.SamplePosition(posCandidata, out NavMeshHit hit, 0.8f, NavMesh.AllAreas))
        {
            return false;
        }

        Collider[] solapados = Physics.OverlapBox(
            hit.position + Vector3.up * 0.45f,
            new Vector3(0.65f, 0.45f, 0.75f),
            Quaternion.identity,
            (1 << 0) | (1 << 6) | (1 << 7),
            QueryTriggerInteraction.Ignore
        );

        if (solapados != null)
        {
            for (int i = 0; i < solapados.Length; i++)
            {
                Collider c = solapados[i];
                if (c == null) continue;
                if (obstaculoPasilloISO != null && (c.gameObject == obstaculoPasilloISO || c.transform.IsChildOf(obstaculoPasilloISO.transform)))
                {
                    continue;
                }
                if (c.name.Contains("Suelo") || c.name.Contains("Floor") || c.bounds.max.y <= hit.position.y + 0.08f)
                {
                    continue;
                }
                return false;
            }
        }

        posValida = new Vector3(hit.position.x, 0.202f, hit.position.z);
        return true;
    }

    public void GestionarObstruccionAutonomaISO(RobotAMR robotAfectado, GameObject obstaculoDetectado)
    {
        if (despachandoDespejeISO) return;
        StartCoroutine(ProtocoloDespejeAutonomoISO(robotAfectado, obstaculoDetectado));
    }

    public static ResultadoHorizonteO1 CalcularProyeccionHorizonte(
        int nuevosPedidos,
        float bateriaAMR01,
        float bateriaAMR02,
        float horaTurnoActual,
        int amrsActivosFlota = 2,
        float pesoPromedioPalletKg = Pedido.PesoReferenciaBaseKg)
    {
        return ModeloCicloETA.CalcularProyeccionHorizonte(
            nuevosPedidos,
            bateriaAMR01,
            bateriaAMR02,
            horaTurnoActual,
            amrsActivosFlota,
            pesoPromedioPalletKg);
    }

    public void ProyectarEstresDeFlota(int nuevosPedidos = 50)
    {
        if (!turnoIniciado) return;
        if (alertaDemandaEnCurso) return;
        alertaDemandaEnCurso = true;

        float bateriaAMR01 = (robotAMR_01 != null && robotAMR_01.EsRecuperableEnTurno) ? robotAMR_01.bateriaActual : 20.0f;
        float bateriaAMR02 = (robotAMR_02 != null && robotAMR_02.EsRecuperableEnTurno) ? robotAMR_02.bateriaActual : 20.0f;
        ObtenerEstadoFlotaReal(out int amrsActivosReales, out _);
        float horaConsulta = RelojSimuladorTurno.HorasTranscurridas;
        string relojTexto = RelojSimuladorTurno.HoraActualFormateada;

        ResultadoHorizonteO1 r = CalcularProyeccionHorizonte(nuevosPedidos, bateriaAMR01, bateriaAMR02, horaConsulta, amrsActivosReales);

        Debug.Log($"<color=#F59E0B>[ANALIZADOR HORIZONTE O(1) - {r.EtiquetaEscenario}]:</color> Reloj {relojTexto} (Restan {r.HorasRestantes:F1}h). Lote: {r.NuevosPedidos} ped ({r.PesoLoteKg:F0} kg). Déficit LiFePO4: -{r.DeficitSoC:F1}% SoC | Carry-over SLA: {r.PorcentajeCarryOver:F0}% | Recomendación: {r.AMRRequeridos} AMRs.");
        DashboardUI.Instance?.RegistrarLog($"<color=#F59E0B><b>[WMS HORIZONTE - {r.EtiquetaEscenario}]:</b></color> Ráfaga de {r.NuevosPedidos} pedidos ({r.PesoLoteKg:F0} kg) a las {relojTexto} (Restan {RelojSimuladorTurno.FormatearDuracionHMS(r.HorasRestantes)} hasta {RelojSimuladorTurno.HoraCierreTurnoTexto}).");
        DashboardUI.Instance?.RegistrarLog($"<color=#EF4444><b>[DICTAMEN O(1)]:</b></color> Déficit LiFePO4: -{r.DeficitSoC:F1}% SoC | Rezago SLA (Carry-over): {r.PorcentajeCarryOver:F0}%. Flota recomendada: {r.AMRRequeridos} AMRs.");

        DashboardUI.Instance?.MostrarAlertaIncertidumbreDemanda(
            r.Escenario, r.HoraTurnoActual, r.HorasRestantes, r.NuevosPedidos,
            r.DeficitSoC, r.AMRRequeridos, r.PorcentajeCarryOver, r.PesoLoteKg
        );
    }

    public void NotificarResolucionAlertaDemanda()
    {
        alertaDemandaEnCurso = false;
    }

    public void IngestarManifiestoDesdeSO()
    {
        if (!turnoIniciado)
        {
            Debug.LogWarning($"[EVE Ingesta JSON]: IngestarManifiestoDesdeSO ignorado porque turnoIniciado == false en '{gameObject.name}' (InstanceID={GetInstanceID()}).");
            return;
        }

        if (!PuedeRecibirNuevosPedidos(out _, out string motivoBloqueo))
        {
            GestorAudioSCADA.Instance?.ReproducirBloqueoIngestaJSON();
            DashboardUI.Instance?.RegistrarLog("<color=#EF4444>[INGESTA BLOQUEADA]:</color> Sin capacidad/admisión bloqueada para nuevos pedidos. Detalle en Buzón.");
            DashboardUI.Instance?.MostrarPopUpExcedeCapacidadActual(0, 0, "Admisión bloqueada");
            if (!string.IsNullOrEmpty(motivoBloqueo))
            {
                DashboardUI.Instance?.RegistrarFeedbackSupervisor($"[BLOQUEO DE INGESTA JSON — {RelojSimuladorTurno.HoraActualFormateada}]: {motivoBloqueo}");
            }
            NotificarCambioEstadoAdmisionJSON();
            return;
        }

        string dirInicial = SelectorArchivosWindows.ResolverDirectorioInicialBandejaERP();

#if UNITY_EDITOR
        string rutaSeleccionada = UnityEditor.EditorUtility.OpenFilePanel("Cargar Lote ERP", dirInicial, "json");
        if (!string.IsNullOrEmpty(rutaSeleccionada))
        {
            ProcesarArchivoManifiesto(rutaSeleccionada);
        }
#elif UNITY_STANDALONE_LINUX
        StartCoroutine(EjecutarSelectorArchivoSOAsync(() =>
        {
            string archivoInicial = dirInicial.EndsWith("/") ? dirInicial : dirInicial + "/";
            var psi = new ProcessStartInfo
            {
                FileName = "zenity",
                Arguments = $"--file-selection --title=\"Cargar Lote ERP\" --filename=\"{archivoInicial}\" --file-filter=\"Archivos JSON (*.json) | *.json\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (Process proc = Process.Start(psi))
            {
                if (proc == null) return string.Empty;
                string salida = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit();
                return proc.ExitCode == 0 ? salida.Trim() : string.Empty;
            }
        }));
#elif UNITY_STANDALONE_WIN
        string dirWindows = SelectorArchivosWindows.NormalizarRutaWindows(dirInicial);
        string rutaSeleccionada = SelectorArchivosWindows.AbrirDialogoJson("Cargar Lote ERP", dirWindows);
        if (!string.IsNullOrEmpty(rutaSeleccionada))
        {
            ProcesarArchivoManifiesto(rutaSeleccionada);
        }
#else
        DashboardUI.Instance?.MostrarPopUpRechazo("Selector de archivos no soportado en esta plataforma.");
#endif
    }

#if !UNITY_EDITOR && UNITY_STANDALONE_LINUX
    private IEnumerator EjecutarSelectorArchivoSOAsync(Func<string> accionSelector)
    {
        Task<string> tarea = Task.Run(() =>
        {
            try
            {
                return accionSelector();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[EVE Selector SO]: {ex.Message}");
                return string.Empty;
            }
        });

        while (!tarea.IsCompleted)
        {
            yield return null;
        }

        string rutaSeleccionada = tarea.Result;
        if (!string.IsNullOrEmpty(rutaSeleccionada))
        {
            ProcesarArchivoManifiesto(rutaSeleccionada);
        }
    }
#endif

    public static bool TryResolverContratoManifiesto(
        Manifiesto lote,
        bool eraArregloRaiz,
        out TipoContratoManifiesto tipoContrato,
        out string motivoError)
    {
        tipoContrato = TipoContratoManifiesto.Explicito;
        motivoError = null;

        if (lote == null)
        {
            motivoError = "Esquema inválido";
            return false;
        }

        string declarado = string.IsNullOrWhiteSpace(lote.tipo_contrato)
            ? string.Empty
            : lote.tipo_contrato.Trim().ToUpperInvariant();

        if (!string.IsNullOrEmpty(declarado))
        {
            if (declarado == Manifiesto.ContratoExplicito)
            {
                tipoContrato = TipoContratoManifiesto.Explicito;
                return true;
            }
            if (declarado == Manifiesto.ContratoPlantilla || declarado == Manifiesto.ContratoDemanda)
            {
                tipoContrato = TipoContratoManifiesto.Plantilla;
                return true;
            }

            motivoError = $"tipo_contrato inválido '{lote.tipo_contrato}' (use '{Manifiesto.ContratoExplicito}' o '{Manifiesto.ContratoPlantilla}').";
            return false;
        }

        int countPedidos = lote.pedidos != null ? lote.pedidos.Count : 0;
        if (eraArregloRaiz || (countPedidos > 0 && (lote.total_pallets <= 0 || lote.total_pallets == countPedidos)))
        {
            tipoContrato = TipoContratoManifiesto.Explicito;
            return true;
        }

        if (lote.total_pallets > 0 && countPedidos != lote.total_pallets)
        {
            motivoError = $"Contrato ambiguo: declare tipo_contrato='{Manifiesto.ContratoPlantilla}' para lotes de volumen ({lote.total_pallets} pal con {countPedidos} plantilla(s)) o cumpla paridad 1:1.";
            return false;
        }

        motivoError = "Esquema inválido";
        return false;
    }

    public static bool TryValidarContratoReglasNegocio(
        Manifiesto lote,
        bool eraArregloRaiz,
        List<Pedido> pedidosFallback,
        bool exigirCoordenadasEnExplicito,
        out TipoContratoManifiesto tipoContrato,
        out string motivoError)
    {
        if (!TryResolverContratoManifiesto(lote, eraArregloRaiz, out tipoContrato, out motivoError))
        {
            return false;
        }

        if (tipoContrato == TipoContratoManifiesto.Explicito)
        {
            if (lote.pedidos == null || lote.pedidos.Count == 0)
            {
                motivoError = "Esquema inválido";
                return false;
            }
            if (lote.total_pallets > 0 && lote.total_pallets != lote.pedidos.Count)
            {
                motivoError = $"Paridad 1:1 inválida: total_pallets ({lote.total_pallets}) != pedidos.Count ({lote.pedidos.Count}).";
                return false;
            }
            if (lote.total_pallets <= 0)
            {
                lote.total_pallets = lote.pedidos.Count;
            }

            var idsVistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var coordsVistas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            float sumaPesos = 0f;

            for (int i = 0; i < lote.pedidos.Count; i++)
            {
                Pedido p = lote.pedidos[i];
                if (p == null)
                {
                    motivoError = $"Esquema inválido: pedido #{i + 1} nulo.";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(p.id_pallet))
                {
                    motivoError = "Esquema inválido: id_pallet obligatorio en contrato EXPLICITO.";
                    return false;
                }
                if (!idsVistos.Add(p.id_pallet.Trim()))
                {
                    motivoError = $"Duplicado en contrato EXPLICITO: id_pallet '{p.id_pallet}' repetido.";
                    return false;
                }
                if (exigirCoordenadasEnExplicito)
                {
                    if (string.IsNullOrWhiteSpace(p.coordenada_bodega))
                    {
                        motivoError = $"Esquema inválido: coordenada_bodega obligatoria para '{p.id_pallet}'.";
                        return false;
                    }
                    if (!coordsVistas.Add(p.coordenada_bodega.Trim()))
                    {
                        motivoError = $"Duplicado en contrato EXPLICITO: coordenada '{p.coordenada_bodega}' repetida.";
                        return false;
                    }
                }
                if (float.IsNaN(p.peso_kg) || float.IsInfinity(p.peso_kg) ||
                    p.peso_kg < Pedido.PesoMinimoIndustrialKg || p.peso_kg > Pedido.PesoMaximoIndustrialKg)
                {
                    motivoError = $"Peso inválido ({p.peso_kg:F1} kg) en '{p.id_pallet}': rango industrial permitido [{Pedido.PesoMinimoIndustrialKg:F0}, {Pedido.PesoMaximoIndustrialKg:F0}] kg.";
                    return false;
                }
                sumaPesos += p.peso_kg;
            }

            if (lote.peso_total_kg > 0f && Mathf.Abs(lote.peso_total_kg - sumaPesos) > 1.0f)
            {
                motivoError = $"Inconsistencia de peso_total_kg: declarado {lote.peso_total_kg:F1} kg vs suma real {sumaPesos:F1} kg.";
                return false;
            }

            return true;
        }

        // PLANTILLA / DEMANDA
        if (lote.total_pallets <= 0)
        {
            motivoError = "Esquema inválido: total_pallets debe ser > 0 en contrato PLANTILLA.";
            return false;
        }

        bool sinPedidos = lote.pedidos == null || lote.pedidos.Count == 0;
        if (sinPedidos)
        {
            if (lote.usar_peso_inventario)
            {
                lote.pedidos = new List<Pedido>();
            }
            else if (pedidosFallback != null && pedidosFallback.Count > 0)
            {
                lote.pedidos = new List<Pedido>(pedidosFallback);
            }
            else
            {
                motivoError = "Esquema inválido";
                return false;
            }
        }

        if (lote.override_peso_kg != 0f &&
            (float.IsNaN(lote.override_peso_kg) || float.IsInfinity(lote.override_peso_kg) ||
             lote.override_peso_kg < Pedido.PesoMinimoIndustrialKg || lote.override_peso_kg > Pedido.PesoMaximoIndustrialKg))
        {
            motivoError = $"override_peso_kg inválido ({lote.override_peso_kg:F1} kg): rango permitido [{Pedido.PesoMinimoIndustrialKg:F0}, {Pedido.PesoMaximoIndustrialKg:F0}] kg.";
            return false;
        }

        if (lote.pedidos != null)
        {
            for (int i = 0; i < lote.pedidos.Count; i++)
            {
                Pedido tpl = lote.pedidos[i];
                if (tpl == null) continue;
                if (float.IsNaN(tpl.peso_kg) || float.IsInfinity(tpl.peso_kg) || tpl.peso_kg < 0f)
                {
                    motivoError = $"Peso negativo o inválido ({tpl.peso_kg:F1} kg) en plantilla #{i + 1}.";
                    return false;
                }
                if (!lote.usar_peso_inventario && lote.override_peso_kg == 0f && tpl.peso_kg != 0f &&
                    (tpl.peso_kg < Pedido.PesoMinimoIndustrialKg || tpl.peso_kg > Pedido.PesoMaximoIndustrialKg))
                {
                    motivoError = $"Peso de plantilla inválido ({tpl.peso_kg:F1} kg): rango permitido [{Pedido.PesoMinimoIndustrialKg:F0}, {Pedido.PesoMaximoIndustrialKg:F0}] kg.";
                    return false;
                }
            }
        }

        return true;
    }

    public static bool TryParsearYValidarManifiesto(
        string json,
        List<Pedido> pedidosFallback,
        out Manifiesto loteValido,
        out string motivoError)
    {
        loteValido = null;
        motivoError = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            motivoError = "Esquema inválido";
            return false;
        }

        string jsonLimpio = json.TrimStart('\uFEFF').Trim();
        if (string.IsNullOrWhiteSpace(jsonLimpio))
        {
            motivoError = "Esquema inválido";
            return false;
        }

        bool eraArregloRaiz = jsonLimpio.StartsWith("[");
        if (eraArregloRaiz)
        {
            if (!jsonLimpio.EndsWith("]"))
            {
                motivoError = "JSON mal formado: arreglo raíz sin cierre ']'";
                return false;
            }
            jsonLimpio = "{\"pedidos\":" + jsonLimpio + "}";
        }

        try
        {
            Manifiesto lote = JsonUtility.FromJson<Manifiesto>(jsonLimpio);
            if (lote == null)
            {
                motivoError = "Esquema inválido";
                return false;
            }

            if (!TryValidarContratoReglasNegocio(
                lote,
                eraArregloRaiz,
                pedidosFallback,
                exigirCoordenadasEnExplicito: false,
                out _,
                out motivoError))
            {
                return false;
            }

            loteValido = lote;
            return true;
        }
        catch (Exception ex)
        {
            motivoError = "JSON mal formado: " + ex.Message;
            return false;
        }
    }

    public void ProcesarArchivoManifiesto(string rutaArchivo)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(rutaArchivo))
            {
                const string msgRutaVacia = "Ruta inválida: no se especificó ningún archivo JSON.";
                Debug.LogWarning($"[EVE Ingesta JSON]: {msgRutaVacia}");
                GestorAudioSCADA.Instance?.ReproducirBloqueoIngestaJSON();
                DashboardUI.Instance?.RegistrarLog($"<color=#EF4444>[INGESTA ERP]:</color> {msgRutaVacia}");
                DashboardUI.Instance?.MostrarPopUpRechazo(msgRutaVacia);
                return;
            }

            if (!File.Exists(rutaArchivo))
            {
                string msgNoExiste = $"Ruta inválida: archivo no encontrado ({Path.GetFileName(rutaArchivo)}).";
                Debug.LogWarning($"[EVE Ingesta JSON]: {msgNoExiste} Ruta='{rutaArchivo}'");
                GestorAudioSCADA.Instance?.ReproducirBloqueoIngestaJSON();
                DashboardUI.Instance?.RegistrarLog($"<color=#EF4444>[INGESTA ERP]:</color> {msgNoExiste}");
                DashboardUI.Instance?.MostrarPopUpRechazo(msgNoExiste);
                return;
            }

            string json;
            using (var reader = new StreamReader(rutaArchivo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            {
                json = reader.ReadToEnd();
            }
            json = string.IsNullOrEmpty(json) ? string.Empty : json.TrimStart('\uFEFF').Trim();

            List<Pedido> fallback = (plantillaPedidosFisicos != null && plantillaPedidosFisicos.Count > 0)
                ? plantillaPedidosFisicos
                : (manifiestoActual != null ? manifiestoActual.pedidos : null);

            if (!TryParsearYValidarManifiesto(json, fallback, out Manifiesto lote, out string motivoError))
            {
                string diagnostico = !string.IsNullOrEmpty(motivoError) ? motivoError : "Esquema inválido";
                string etiquetaPopup = diagnostico.StartsWith("JSON mal formado", StringComparison.OrdinalIgnoreCase)
                    ? "JSON mal formado"
                    : "Esquema inválido";

                Debug.LogWarning($"[EVE Ingesta JSON]: Error procesando '{rutaArchivo}': {diagnostico}");
                GestorAudioSCADA.Instance?.ReproducirBloqueoIngestaJSON();
                DashboardUI.Instance?.RegistrarLog($"<color=#EF4444>[INGESTA ERP]:</color> Rechazo de '{Path.GetFileName(rutaArchivo)}' — {diagnostico}");
                DashboardUI.Instance?.MostrarPopUpRechazo(etiquetaPopup);
                return;
            }

            EvaluarIngestaAutonoma(lote);
        }
        catch (Exception ex)
        {
            string detalleEx = $"Error leyendo archivo: {ex.Message}";
            Debug.LogWarning($"[EVE Ingesta JSON]: Error procesando '{rutaArchivo}': {detalleEx}");
            GestorAudioSCADA.Instance?.ReproducirBloqueoIngestaJSON();
            DashboardUI.Instance?.RegistrarLog($"<color=#EF4444>[INGESTA ERP]:</color> {detalleEx}");
            DashboardUI.Instance?.MostrarPopUpRechazo("Ruta inválida");
        }
    }

    public static ResultadoEvaluacionSLA CalcularEvaluacionSLA(
        int palletsEnColaActual,
        int nuevosPallets,
        float horaTurnoActual,
        bool flotaEscaladaDualActual = false,
        int amrsOperativosDisponibles = 2,
        bool bloqueadoPorFaltaSoporte = false,
        string motivoBloqueoSoporte = "")
    {
        float horasRestantes = RelojSimuladorTurno.CalcularHorasRestantesDesde(horaTurnoActual);
        string horaFormateada = RelojSimuladorTurno.FormatearHoraRelojNocturno(horaTurnoActual);
        int cuposPisoViva = Mathf.Clamp(amrsOperativosDisponibles, 0, 2);

        float capacidad1AMR = (cuposPisoViva >= 1 ? TasaNominalFisica1AMR : 0f) * horasRestantes;
        float capacidad2AMRs = cuposPisoViva >= 2 ? (TasaNominalFisica2AMRs * horasRestantes) : capacidad1AMR;
        int cupoDisponible = (bloqueadoPorFaltaSoporte || cuposPisoViva == 0)
            ? 0
            : Mathf.Max(0, Mathf.FloorToInt(capacidad2AMRs) - palletsEnColaActual);

        if (nuevosPallets <= 0)
        {
            return new ResultadoEvaluacionSLA
            {
                Decision = DecisionAdmisionSLA.Invalido,
                NuevosPallets = nuevosPallets,
                ProyeccionCola = palletsEnColaActual,
                CupoDisponibleActual = cupoDisponible,
                HorasRestantes = horasRestantes,
                Capacidad1AMR = capacidad1AMR,
                Capacidad2AMRs = capacidad2AMRs,
                AMRRequeridos = 0,
                ETAHoras = 0f,
                FeedbackTecnico = string.Empty
            };
        }

        int proyeccionCola = palletsEnColaActual + nuevosPallets;

        if (bloqueadoPorFaltaSoporte || cuposPisoViva == 0)
        {
            string causa = !string.IsNullOrEmpty(motivoBloqueoSoporte)
                ? motivoBloqueoSoporte
                : "Unidad de soporte/reserva perdida o flota degradada en turno";
            string feedbackBloqueo = $"[BLOQUEO DE ADMISIÓN — MODO CONTINUIDAD] Lote rechazado (+{nuevosPallets} pal | Cola activa: {palletsEnColaActual} pal).\n" +
                                     $"Cupo máximo disponible actual: 0 pallets.\n" +
                                     $"Política de tiempo: Reloj oficial {horaFormateada} (restan {RelojSimuladorTurno.FormatearDuracionHMS(horasRestantes)} hasta {RelojSimuladorTurno.HoraCierreTurnoTexto} | recarga inductiva 2h).\n" +
                                     $"Política de peso: Rango industrial 850–1250 kg (base {Pedido.PesoReferenciaBaseKg:F0} kg/pallet).\n" +
                                     $"Causa: {causa}.\n" +
                                     $"Flota viva concluye cola asignada sin admitir nuevos pedidos.";
            return new ResultadoEvaluacionSLA
            {
                Decision = DecisionAdmisionSLA.Rechazado,
                NuevosPallets = nuevosPallets,
                ProyeccionCola = proyeccionCola,
                CupoDisponibleActual = 0,
                HorasRestantes = horasRestantes,
                Capacidad1AMR = capacidad1AMR,
                Capacidad2AMRs = capacidad2AMRs,
                AMRRequeridos = 3,
                ETAHoras = 0f,
                FeedbackTecnico = feedbackBloqueo
            };
        }

        if (proyeccionCola <= capacidad1AMR)
        {
            float tasaActual = (flotaEscaladaDualActual && cuposPisoViva >= 2) ? TasaNominalFisica2AMRs : TasaNominalFisica1AMR;
            return new ResultadoEvaluacionSLA
            {
                Decision = DecisionAdmisionSLA.Aprobado1AMR,
                NuevosPallets = nuevosPallets,
                ProyeccionCola = proyeccionCola,
                CupoDisponibleActual = cupoDisponible,
                HorasRestantes = horasRestantes,
                Capacidad1AMR = capacidad1AMR,
                Capacidad2AMRs = capacidad2AMRs,
                AMRRequeridos = (flotaEscaladaDualActual && cuposPisoViva >= 2) ? 2 : 1,
                ETAHoras = proyeccionCola / tasaActual,
                FeedbackTecnico = string.Empty
            };
        }
        else if (cuposPisoViva >= 2 && proyeccionCola <= capacidad2AMRs)
        {
            return new ResultadoEvaluacionSLA
            {
                Decision = DecisionAdmisionSLA.EscaladoDual2AMRs,
                NuevosPallets = nuevosPallets,
                ProyeccionCola = proyeccionCola,
                CupoDisponibleActual = cupoDisponible,
                HorasRestantes = horasRestantes,
                Capacidad1AMR = capacidad1AMR,
                Capacidad2AMRs = capacidad2AMRs,
                AMRRequeridos = 2,
                ETAHoras = proyeccionCola / TasaNominalFisica2AMRs,
                FeedbackTecnico = string.Empty
            };
        }
        else
        {
            float capacidadUnitariaReal = TasaNominalFisica1AMR * Mathf.Max(0.1f, horasRestantes);
            int amrRequeridos = Mathf.Max(cuposPisoViva + 1, Mathf.CeilToInt(proyeccionCola / capacidadUnitariaReal));
            float cargaNominalToneladas = (nuevosPallets * Pedido.PesoReferenciaBaseKg) / 1000f;
            float cargaMinToneladas = (nuevosPallets * Pedido.PesoMinimoIndustrialKg) / 1000f;
            float cargaMaxToneladas = (nuevosPallets * Pedido.PesoMaximoIndustrialKg) / 1000f;
            string feedback = $"[REPORTE SLA — EXCEDE CAPACIDAD ACTUAL] Lote rechazado (+{nuevosPallets} pal | Cola actual: {palletsEnColaActual} pal | Proyección: {proyeccionCola} pal).\n" +
                              $"Cupo máximo disponible actual: {cupoDisponible} pallets.\n" +
                              $"Política de tiempo: Reloj oficial {horaFormateada} (restan {RelojSimuladorTurno.FormatearDuracionHMS(horasRestantes)} hasta {RelojSimuladorTurno.HoraCierreTurnoTexto} | techo operativo: {capacidad2AMRs:F0} pallets | recarga inductiva 2h).\n" +
                              $"Política de peso: Rango industrial 850–1250 kg (base {Pedido.PesoReferenciaBaseKg:F0} kg/pallet | lote ≈ {cargaNominalToneladas:F1} t, rango {cargaMinToneladas:F1}–{cargaMaxToneladas:F1} t).\n" +
                              $"Flota requerida: {amrRequeridos} AMRs en piso + 1 AMR soporte ({amrRequeridos + 1} totales).";
            return new ResultadoEvaluacionSLA
            {
                Decision = DecisionAdmisionSLA.Rechazado,
                NuevosPallets = nuevosPallets,
                ProyeccionCola = proyeccionCola,
                CupoDisponibleActual = cupoDisponible,
                HorasRestantes = horasRestantes,
                Capacidad1AMR = capacidad1AMR,
                Capacidad2AMRs = capacidad2AMRs,
                AMRRequeridos = amrRequeridos,
                ETAHoras = 0f,
                FeedbackTecnico = feedback
            };
        }
    }

    public int CalcularCupoMaximoDisponibleActual(
        out float capacidadTechoTotal,
        out int amrsPisoDisponibles,
        out bool bloqueoAdmision,
        out string motivoBloqueo)
    {
        ObtenerEstadoFlotaReal(out amrsPisoDisponibles, out _);
        float horasRestantes = RelojSimuladorTurno.HorasRestantesHastaCierre;
        int cuposPisoViva = Mathf.Clamp(amrsPisoDisponibles, 0, 2);
        capacidadTechoTotal = cuposPisoViva >= 2
            ? (TasaNominalFisica2AMRs * horasRestantes)
            : ((cuposPisoViva >= 1 ? TasaNominalFisica1AMR : 0f) * horasRestantes);

        bool bloqueoSoporte = admisionNuevosPedidosBloqueada ||
                              (TieneFlotaAsignadaEnEscena() && TotalIncidentesCriticosTurno > 0 &&
                               (contadorFallasHardwareTurno > 0 || !HayUnidadSoporteDisponible()));

        if (turnoCerrado || operacionDetenidaPorSeguridad || turnoEnFaseCritica)
        {
            bloqueoAdmision = true;
            motivoBloqueo = turnoCerrado && !string.IsNullOrEmpty(motivoCierreTurno)
                ? motivoCierreTurno
                : (!string.IsNullOrEmpty(motivoFaseCritica) ? motivoFaseCritica : "Cierre total de turno (0 AMRs operativos).");
            return 0;
        }

        IReceptorMuelleM5 tms = ReceptorMuelleM5;
        if (tms != null && tms.TodosLosMuellesClausuradosPorIncidente())
        {
            bloqueoAdmision = true;
            motivoBloqueo = "Bloqueo total de muelles (01, 02 y 03 clausurados por incidente).";
            return 0;
        }

        if (tms != null && !tms.TieneAlgunMuelleOperativoSinBloqueoHumano())
        {
            bloqueoAdmision = true;
            motivoBloqueo = "Sin muelles operativos disponibles (clausura/inspección activa en muelles 01-03).";
            return 0;
        }

        if (bloqueoSoporte || cuposPisoViva == 0)
        {
            bloqueoAdmision = true;
            motivoBloqueo = !string.IsNullOrEmpty(motivoBloqueoAdmision) ? motivoBloqueoAdmision : "Soporte/reserva perdido o flota degradada.";
            return 0;
        }

        int cupo = Mathf.Max(0, Mathf.FloorToInt(capacidadTechoTotal) - palletsEnColaWMS);
        if (inventarioEstanteriasActivo)
        {
            int stockLibre = StockDisponibleTotal;
            if (stockLibre <= 0)
            {
                bloqueoAdmision = true;
                motivoBloqueo = "Stock físico agotado en las estanterías operativas (0 pallets disponibles).";
                return 0;
            }
            cupo = Mathf.Min(cupo, stockLibre);
        }

        if (RelojSimuladorTurno.TurnoSuperoCierre || cupo <= 0)
        {
            bloqueoAdmision = true;
            motivoBloqueo = "Capacidad horaria del turno agotada (cupo disponible: 0 pallets).";
            return 0;
        }

        bloqueoAdmision = false;
        motivoBloqueo = string.Empty;
        return cupo;
    }

    public bool PuedeRecibirNuevosPedidos(out int cupoMaximoDisponible, out string motivoBloqueo)
    {
        cupoMaximoDisponible = CalcularCupoMaximoDisponibleActual(out _, out _, out bool bloqueo, out motivoBloqueo);
        return !bloqueo && cupoMaximoDisponible > 0;
    }

    public static float CalcularTiempoCicloReferenciaSeg(float pesoKg)
    {
        return ModeloCicloETA.CalcularTiempoCicloReferenciaSeg(pesoKg);
    }

    public static float CalcularFactorMasaCiclo(float pesoKg, bool modoDegradacion = false)
    {
        return ModeloCicloETA.CalcularFactorMasaCiclo(pesoKg, modoDegradacion);
    }

    public static float CalcularFactorEnergiaLiFePO4(float bateriaPct, RobotAMR.EstadoRobot estado = RobotAMR.EstadoRobot.Inactivo)
    {
        if (estado == RobotAMR.EstadoRobot.Apagado ||
            estado == RobotAMR.EstadoRobot.FueraDeServicio_Danado ||
            estado == RobotAMR.EstadoRobot.Interrumpido)
        {
            return 0f;
        }

        float u = Mathf.Clamp01((bateriaPct - RobotAMR.UmbralSeguridadLiFePO4) / RobotAMR.VentanaRecargaNominalPct);
        return Mathf.Clamp(0.70f + (0.60f * u), 0.50f, 1.00f);
    }

    public static float CalcularFactorHolguraTemporalSLA(int palletsCola, float horasRestantes, int amrsActivos = 1)
    {
        return ModeloCicloETA.CalcularFactorHolguraTemporalSLA(palletsCola, horasRestantes, amrsActivos);
    }

    public static string ConstruirMotivoCaidaEficienciaDual(
        float peso1,
        float soc1,
        bool deg1,
        float peso2,
        float soc2,
        bool deg2,
        int palletsCola,
        float horasRestantes,
        bool blq1 = false,
        bool blq2 = false,
        RobotAMR.EstadoRobot est1 = RobotAMR.EstadoRobot.Inactivo,
        RobotAMR.EstadoRobot est2 = RobotAMR.EstadoRobot.Inactivo,
        bool amr03Activo = false,
        float soc3 = 80f,
        bool blq3 = false,
        RobotAMR.EstadoRobot est3 = RobotAMR.EstadoRobot.Inactivo)
    {
        List<string> causas = new List<string>(4);
        float pesoMax = Mathf.Max(peso1, peso2);
        if (pesoMax >= 1150f)
        {
            causas.Add($"sobrepeso de carga industrial ({pesoMax:F0} kg frente a base {Pedido.PesoReferenciaBaseKg:F0} kg, reduciendo tracción cargada y velocidad en rampa)");
        }

        float socMin = amr03Activo ? Mathf.Min(soc1, Mathf.Min(soc2, soc3)) : Mathf.Min(soc1, soc2);
        if (deg1 || deg2 || socMin < 50f)
        {
            string detallePot = (deg1 || deg2) ? "con reducción de potencia activa (<20% SoC)" : "penalizando autonomía LiFePO4";
            causas.Add($"nivel energético LiFePO4 en {socMin:F1}% SoC {detallePot}");
        }

        if (blq1 || blq2 || (amr03Activo && blq3))
        {
            causas.Add($"espera operativa sostenida (>{UmbralMicroEsperaSeg:F0}s en Mutex/cruce VDA/LiDAR/muelle)");
        }

        bool indisponible = EsEstadoPenalizadoDisponibilidad(est1) ||
                            EsEstadoPenalizadoDisponibilidad(est2) ||
                            (amr03Activo && EsEstadoPenalizadoDisponibilidad(est3));
        if (indisponible)
        {
            causas.Add("unidad(es) en recarga inductiva o indisponibilidad operativa");
        }

        if (causas.Count == 0)
        {
            causas.Add($"degradación combinada de desempeño operativo (pesos {peso1:F0}/{peso2:F0} kg, SoC {soc1:F1}%/{soc2:F1}%)");
        }

        return string.Join("; ", causas);
    }

    private static bool EsEstadoPenalizadoDisponibilidad(RobotAMR.EstadoRobot estado)
    {
        return estado == RobotAMR.EstadoRobot.Recargando ||
               estado == RobotAMR.EstadoRobot.Interrumpido ||
               estado == RobotAMR.EstadoRobot.Apagado ||
               estado == RobotAMR.EstadoRobot.FueraDeServicio_Danado;
    }

    public static float CalcularFactorDisponibilidadEstado(
        RobotAMR.EstadoRobot estado,
        bool enEsperaBloqueada = false)
    {
        if (estado == RobotAMR.EstadoRobot.Apagado ||
            estado == RobotAMR.EstadoRobot.FueraDeServicio_Danado)
        {
            return 0f;
        }

        if (estado == RobotAMR.EstadoRobot.Interrumpido)
        {
            return 0.25f;
        }

        if (estado == RobotAMR.EstadoRobot.Recargando)
        {
            return 0.35f;
        }

        if (enEsperaBloqueada)
        {
            return 0.72f;
        }

        return 1.0f;
    }

    public static float CalcularEficienciaUnitariaAMR(
        float pesoKg,
        float bateriaPct,
        int palletsCola,
        float horasRestantes,
        int amrsActivos = 1,
        RobotAMR.EstadoRobot estado = RobotAMR.EstadoRobot.Inactivo,
        bool modoDegradacion = false,
        bool enEsperaBloqueada = false)
    {
        // Eficiencia Operativa pura de la unidad (desacoplada de la holgura SLA de cola/turno)
        float eficiencia = 100.0f
            * CalcularFactorMasaCiclo(pesoKg, modoDegradacion)
            * CalcularFactorEnergiaLiFePO4(bateriaPct, estado)
            * CalcularFactorDisponibilidadEstado(estado, enEsperaBloqueada);
        return Mathf.Clamp(eficiencia, 0.0f, 100.0f);
    }

    public static float CalcularEficienciaPromedioDual(float eficienciaAMR01, float eficienciaAMR02)
    {
        return (eficienciaAMR01 + eficienciaAMR02) * 0.5f;
    }

    public static string FormatearDuracionHM(float horas)
    {
        if (float.IsNaN(horas) || float.IsInfinity(horas) || horas >= 100f)
        {
            return ">99h";
        }
        if (horas <= 0f)
        {
            return "00:00";
        }
        int totalMinutos = Mathf.CeilToInt(horas * 60f);
        int hh = totalMinutos / 60;
        int mm = totalMinutos % 60;
        return $"{hh:00}:{mm:00}";
    }

    private static float CalcularPesoEvaluacionPedidos(List<Pedido> pedidos, Manifiesto loteFallback)
    {
        if (pedidos != null && pedidos.Count > 0)
        {
            float sumaReal = 0f;
            int validosReal = 0;
            for (int i = 0; i < pedidos.Count; i++)
            {
                Pedido p = pedidos[i];
                if (p == null || p.peso_kg <= 0f) continue;
                sumaReal += p.peso_kg;
                validosReal++;
            }
            if (validosReal > 0)
            {
                return sumaReal / validosReal;
            }
        }
        return CalcularPesoEvaluacionLote(loteFallback);
    }

    private static float CalcularPesoEvaluacionLote(Manifiesto lote)
    {
        if (lote == null)
        {
            return Pedido.PesoReferenciaBaseKg;
        }
        if (lote.override_peso_kg >= Pedido.PesoMinimoIndustrialKg && lote.override_peso_kg <= Pedido.PesoMaximoIndustrialKg)
        {
            return lote.override_peso_kg;
        }
        if (lote.pedidos == null || lote.pedidos.Count == 0)
        {
            return Pedido.PesoReferenciaBaseKg;
        }

        float suma = 0f;
        int validos = 0;
        for (int i = 0; i < lote.pedidos.Count; i++)
        {
            Pedido p = lote.pedidos[i];
            if (p == null || p.peso_kg <= 0f) continue;
            suma += p.peso_kg;
            validos++;
        }

        if (validos == 0) return Pedido.PesoReferenciaBaseKg;
        return suma / validos;
    }

    private static float ResolverPesoEvaluacionUnidad(
        RobotAMR amr,
        ref float pesoUltimoActivo,
        Pedido pedidoFallback,
        bool mantenerContextoCola)
    {
        if (amr != null && amr.PedidoActual != null && amr.PedidoActual.peso_kg > 0f)
        {
            pesoUltimoActivo = amr.PedidoActual.peso_kg;
            return pesoUltimoActivo;
        }

        if (pedidoFallback != null && pedidoFallback.peso_kg > 0f)
        {
            pesoUltimoActivo = pedidoFallback.peso_kg;
            return pesoUltimoActivo;
        }

        if (mantenerContextoCola && pesoUltimoActivo > 0f)
        {
            return pesoUltimoActivo;
        }

        return Pedido.PesoReferenciaBaseKg;
    }

    private static bool ActualizarBloqueoSostenido(
        RobotAMR amr,
        ref float timerBloqueo,
        float dt,
        bool usarSuavizadoEWMA)
    {
        if (amr != null && amr.EstaDetenidoPorEsperaOTransporteBloqueado)
        {
            if (usarSuavizadoEWMA)
            {
                timerBloqueo += dt;
            }
            return timerBloqueo >= UmbralMicroEsperaSeg;
        }

        timerBloqueo = 0f;
        return false;
    }

    public void EvaluarEficienciaOperativaYEscalamiento(Pedido pedidoRecienAsignado = null, bool permitirDespachoInmediato = true)
    {
        EvaluarEficienciaOperativaYEscalamiento(pedidoRecienAsignado, permitirDespachoInmediato, usarSuavizadoEWMA: false);
    }

    private void EvaluarEficienciaOperativaYEscalamiento(
        Pedido pedidoRecienAsignado,
        bool permitirDespachoInmediato,
        bool usarSuavizadoEWMA)
    {
        double ahora = RelojSimuladorTurno.SegundosTranscurridos;
        float dt = (ultimoTimestampEvaluacionEficiencia >= 0.0 && ahora >= ultimoTimestampEvaluacionEficiencia)
            ? Mathf.Clamp((float)(ahora - ultimoTimestampEvaluacionEficiencia), 0.05f, 2.0f)
            : 1.0f;
        ultimoTimestampEvaluacionEficiencia = ahora;

        float horasRestantes = RelojSimuladorTurno.HorasRestantesHastaCierre;
        bool hayColaOVuelo = palletsEnColaWMS > 0 || ContarMisionesEnVuelo() > 0;

        float peso1 = ResolverPesoEvaluacionUnidad(robotAMR_01, ref pesoUltimoActivoAMR01, pedidoRecienAsignado, hayColaOVuelo);
        float soc1 = robotAMR_01 != null ? robotAMR_01.bateriaActual : 80.0f;
        RobotAMR.EstadoRobot est1 = robotAMR_01 != null ? robotAMR_01.estadoActual : RobotAMR.EstadoRobot.Inactivo;
        bool deg1 = robotAMR_01 != null && robotAMR_01.EnPotenciaReducidaBateria;
        bool blq1 = ActualizarBloqueoSostenido(robotAMR_01, ref tiempoBloqueoContinuoAMR01, dt, usarSuavizadoEWMA);

        Pedido fallback2 = (pedidoRecienAsignado != null && pedidoRecienAsignado.peso_kg >= 1150f) ? pedidoRecienAsignado : null;
        float peso2 = ResolverPesoEvaluacionUnidad(robotAMR_02, ref pesoUltimoActivoAMR02, fallback2, hayColaOVuelo);
        float soc2 = robotAMR_02 != null ? robotAMR_02.bateriaActual : 80.0f;
        RobotAMR.EstadoRobot est2 = robotAMR_02 != null ? robotAMR_02.estadoActual : RobotAMR.EstadoRobot.Inactivo;
        bool deg2 = robotAMR_02 != null && robotAMR_02.EnPotenciaReducidaBateria;
        bool blq2 = ActualizarBloqueoSostenido(robotAMR_02, ref tiempoBloqueoContinuoAMR02, dt, usarSuavizadoEWMA);

        float peso3 = ResolverPesoEvaluacionUnidad(robotAMR_03, ref pesoUltimoActivoAMR03, null, hayColaOVuelo);
        float soc3 = robotAMR_03 != null ? robotAMR_03.bateriaActual : 80.0f;
        RobotAMR.EstadoRobot est3 = robotAMR_03 != null ? robotAMR_03.estadoActual : RobotAMR.EstadoRobot.Inactivo;
        bool deg3 = robotAMR_03 != null && robotAMR_03.EnPotenciaReducidaBateria;
        bool blq3 = ActualizarBloqueoSostenido(robotAMR_03, ref tiempoBloqueoContinuoAMR03, dt, usarSuavizadoEWMA);

        float eta1SingleRaw = CalcularEficienciaUnitariaAMR(peso1, soc1, palletsEnColaWMS, horasRestantes, 1, est1, deg1, blq1);
        float holguraSLA1 = CalcularFactorHolguraTemporalSLA(palletsEnColaWMS, horasRestantes, 1);
        ObtenerEstadoFlotaReal(out int amrsPisoDisponibles, out _);

        bool requiereApoyoDual = eta1SingleRaw < UmbralEficienciaSegundoAMR || holguraSLA1 < (UmbralEficienciaSegundoAMR / 100f);
        bool condicionEscalar = !flotaEscaladaDual && !operacionDetenidaPorSeguridad && !turnoEnFaseCritica &&
                                palletsEnColaWMS > 0 && amrsPisoDisponibles >= 2 && requiereApoyoDual;
        if (condicionEscalar)
        {
            tiempoCumplidoRepliegue = 0f;
            if (!usarSuavizadoEWMA)
            {
                tiempoCumplidoEscalamiento = VentanaHisteresisEscalamientoSeg;
            }
            else
            {
                tiempoCumplidoEscalamiento += dt;
            }

            if (tiempoCumplidoEscalamiento >= VentanaHisteresisEscalamientoSeg)
            {
                tiempoCumplidoEscalamiento = 0f;
                flotaEscaladaDual = true;
                RobotAMR reactivado = ActivarUnidadDisponibleDesdeBanca(robotAMR_02);
                RefrescarEstadoFlotaEnDashboard();
                DashboardUI.Instance?.RegistrarLog($"<color=#38BDF8>[ESCALAMIENTO DUAL]:</color> Ef. Op={eta1SingleRaw:F1}% | Presión cola={(holguraSLA1 * 100f):F0}%. Activando apoyo dual en piso.");

                if (permitirDespachoInmediato && turnoIniciado && palletsEnColaWMS > ContarMisionesEnVuelo())
                {
                    DespacharColaDisponible(reactivado != null ? reactivado : robotAMR_02);
                }
            }
        }
        else
        {
            tiempoCumplidoEscalamiento = 0f;
        }

        int nModo = flotaEscaladaDual ? 2 : 1;
        float raw1 = CalcularEficienciaUnitariaAMR(peso1, soc1, palletsEnColaWMS, horasRestantes, nModo, est1, deg1, blq1);
        float raw2 = flotaEscaladaDual
            ? CalcularEficienciaUnitariaAMR(peso2, soc2, palletsEnColaWMS, horasRestantes, 2, est2, deg2, blq2)
            : CalcularEficienciaUnitariaAMR(Pedido.PesoReferenciaBaseKg, soc2, palletsEnColaWMS > 0 && robotAMR_02 != null && EstaEnMisionActiva(robotAMR_02) ? palletsEnColaWMS : 0, horasRestantes, 1, est2, deg2, blq2);
        bool amr03ActivoEnPiso = robotAMR_03 != null &&
                                 robotAMR_03.gameObject.activeInHierarchy &&
                                 ((PuedeOperarAMR03EnPista() && !robotAMR_03.EnReservaBanca &&
                                   (EstaEnMisionActiva(robotAMR_03) ||
                                    est3 == RobotAMR.EstadoRobot.Recargando ||
                                    TieneContingenciaTitularActiva())) ||
                                  EstaEnMisionActiva(robotAMR_03));
        float raw3 = CalcularEficienciaUnitariaAMR(
            peso3,
            soc3,
            amr03ActivoEnPiso ? palletsEnColaWMS : 0,
            horasRestantes,
            flotaEscaladaDual ? 2 : 1,
            est3,
            deg3,
            blq3);

        if (usarSuavizadoEWMA)
        {
            const float alpha = 0.25f;
            ewmaEficienciaAMR01 = Mathf.Lerp(ewmaEficienciaAMR01, raw1, alpha);
            ewmaEficienciaAMR02 = Mathf.Lerp(ewmaEficienciaAMR02, raw2, alpha);
            ewmaEficienciaAMR03 = Mathf.Lerp(ewmaEficienciaAMR03, raw3, alpha);
        }
        else
        {
            ewmaEficienciaAMR01 = raw1;
            ewmaEficienciaAMR02 = raw2;
            ewmaEficienciaAMR03 = raw3;
        }

        EficienciaUnitariaAMR01 = ewmaEficienciaAMR01;
        EficienciaUnitariaAMR02 = ewmaEficienciaAMR02;
        EficienciaUnitariaAMR03 = ewmaEficienciaAMR03;

        if (flotaEscaladaDual)
        {
            float suma = 0f;
            int conteoActivos = 0;
            if (robotAMR_01 == null || robotAMR_01.EsRecuperableEnTurno || EstaEnMisionActiva(robotAMR_01))
            {
                suma += EficienciaUnitariaAMR01;
                conteoActivos++;
            }
            if (robotAMR_02 == null || robotAMR_02.EsRecuperableEnTurno || EstaEnMisionActiva(robotAMR_02))
            {
                suma += EficienciaUnitariaAMR02;
                conteoActivos++;
            }
            if (amr03ActivoEnPiso)
            {
                suma += EficienciaUnitariaAMR03;
                conteoActivos++;
            }

            EficienciaPromedioDual = conteoActivos > 0
                ? (suma / conteoActivos)
                : CalcularEficienciaPromedioDual(EficienciaUnitariaAMR01, EficienciaUnitariaAMR02);

            if (palletsEnColaWMS > 0 && EficienciaPromedioDual < UmbralEficienciaDualBuzon)
            {
                if (usarSuavizadoEWMA)
                {
                    tiempoBajoUmbralEficienciaDual += dt;
                }
                else
                {
                    tiempoBajoUmbralEficienciaDual = VentanaPersistenciaAlertaEficienciaSeg;
                }

                if (tiempoBajoUmbralEficienciaDual >= VentanaPersistenciaAlertaEficienciaSeg)
                {
                    AlertaEficienciaDualActiva = true;
                    string relojTexto = RelojSimuladorTurno.HoraActualFormateada;
                    string motivoExplicito = ConstruirMotivoCaidaEficienciaDual(
                        peso1, soc1, deg1, peso2, soc2, deg2, palletsEnColaWMS, horasRestantes,
                        blq1, blq2, est1, est2, amr03ActivoEnPiso, soc3, blq3, est3);
                    UltimoDiagnosticoEficienciaDual =
                        $"[EFICIENCIA OPERATIVA BAJA — {relojTexto}] Promedio flota activa: {EficienciaPromedioDual:F1}% (umbral < {UmbralEficienciaDualBuzon:F1}%).\n" +
                        $"Motivo (<78%): {motivoExplicito}.\n" +
                        $"AMR-01: {EficienciaUnitariaAMR01:F1}% ({peso1:F0} kg | {soc1:F1}% SoC) | AMR-02: {EficienciaUnitariaAMR02:F1}% ({peso2:F0} kg | {soc2:F1}% SoC) | AMR-03: {EficienciaUnitariaAMR03:F1}% ({soc3:F1}% SoC).\n" +
                        $"Cola activa: {palletsEnColaWMS} pal | Restan {RelojSimuladorTurno.FormatearDuracionHMS(horasRestantes)} hasta {RelojSimuladorTurno.HoraCierreTurnoTexto}.\n" +
                        "Acción: Operación continúa normalmente con la flota activa en piso manteniendo relevo/soporte disponible.";

                    if (!alertaEficienciaDualReportadaEnEpisodio)
                    {
                        alertaEficienciaDualReportadaEnEpisodio = true;
                        DashboardUI.Instance?.RegistrarFeedbackSupervisor(UltimoDiagnosticoEficienciaDual);
                        DashboardUI.Instance?.RegistrarLog($"<color=#F59E0B>[EFICIENCIA OPERATIVA]:</color> Promedio flota activa en {EficienciaPromedioDual:F1}% (<{UmbralEficienciaDualBuzon:F0}%). Motivo: {motivoExplicito}. Diagnóstico enviado al Buzón; operación continúa.");
                    }
                }
            }
            else
            {
                tiempoBajoUmbralEficienciaDual = 0f;
                if (EficienciaPromedioDual >= UmbralEficienciaDualBuzon + 3.0f || palletsEnColaWMS == 0)
                {
                    AlertaEficienciaDualActiva = false;
                    alertaEficienciaDualReportadaEnEpisodio = false;
                }
            }

            // Histéresis de repliegue (2 -> 1 AMR): banda >= 90% y baja presión de cola sostenida
            bool condicionReplegar = usarSuavizadoEWMA &&
                                     palletsEnColaWMS > 0 &&
                                     palletsEnColaWMS <= 6 &&
                                     EficienciaPromedioDual >= UmbralEficienciaRepliegueBanca;
            if (condicionReplegar)
            {
                tiempoCumplidoRepliegue += dt;
                if (tiempoCumplidoRepliegue >= VentanaHisteresisRepliegueSeg)
                {
                    tiempoCumplidoRepliegue = 0f;
                    flotaEscaladaDual = false;
                    RobotAMR excedente = ElegirUnidadParaBancaPostEntrega();
                    if (excedente != null)
                    {
                        if (excedente == robotAMR_03 && !TieneContingenciaTitularActiva())
                        {
                            RevocarEmergenciaYReplegarAMR03("Histéresis de repliegue sin contingencia titular activa");
                        }
                        else
                        {
                            EnviarUnidadABancaDeReserva(excedente);
                        }
                        DashboardUI.Instance?.RegistrarLog($"<color=#A855F7>[HISTÉRESIS FLOTA]:</color> η promedio = {EficienciaPromedioDual:F1}% (>= {UmbralEficienciaRepliegueBanca:F0}%) y cola baja ({palletsEnColaWMS} pal). Replegando {excedente.idRobot} a banca post-entrega.");
                    }
                    else
                    {
                        RefrescarEstadoFlotaEnDashboard();
                    }
                }
            }
            else
            {
                tiempoCumplidoRepliegue = 0f;
            }
        }
        else
        {
            tiempoBajoUmbralEficienciaDual = 0f;
            if (amr03ActivoEnPiso && (robotAMR_01 == null || !robotAMR_01.EsRecuperableEnTurno))
            {
                EficienciaPromedioDual = EficienciaUnitariaAMR03;
            }
            else if (relevo24_7Activo && robotAMR_02 != null && robotAMR_02.EsRecuperableEnTurno)
            {
                EficienciaPromedioDual = EficienciaUnitariaAMR02;
            }
            else
            {
                EficienciaPromedioDual = EficienciaUnitariaAMR01;
            }
            AlertaEficienciaDualActiva = false;
            alertaEficienciaDualReportadaEnEpisodio = false;
        }

        ActualizarPredictibilidadSLATurno();
        DashboardUI.Instance?.ActualizarEficienciaFlota(
            EficienciaUnitariaAMR01,
            EficienciaUnitariaAMR02,
            EficienciaUnitariaAMR03,
            EficienciaPromedioDual,
            flotaEscaladaDual);
    }

    public float CalcularTiempoCicloEfectivoSeg(out int muestrasEmpiricas)
    {
        float factorEff = Mathf.Clamp(EficienciaPromedioDual / 100f, 0.25f, 1.0f);
        float tTeoAdj = TiempoCicloFisicoNominalSeg / factorEff;

        double sumaEmpirica = 0d;
        int k = 0;
        RobotAMR[] unidades = { robotAMR_01, robotAMR_02, robotAMR_03 };
        for (int i = 0; i < unidades.Length; i++)
        {
            RobotAMR r = unidades[i];
            if (r == null || r.MetricasTurno == null || r.MetricasTurno.DuracionesCiclosSeg == null) continue;
            List<float> duraciones = r.MetricasTurno.DuracionesCiclosSeg;
            for (int j = 0; j < duraciones.Count; j++)
            {
                float d = duraciones[j];
                if (!float.IsNaN(d) && !float.IsInfinity(d) && d > 0f)
                {
                    sumaEmpirica += d;
                    k++;
                }
            }
        }

        muestrasEmpiricas = k;
        double numerador = ((double)PesoPrioriBayesianoCiclos * tTeoAdj) + sumaEmpirica;
        double denominador = (double)PesoPrioriBayesianoCiclos + k;
        return Mathf.Max(30.0f, (float)(numerador / denominador));
    }

    public float EstimarSegundosRestantesPedidoEnVuelo(RobotAMR amr, float tiempoCicloRefSeg)
    {
        float cicloRef = Mathf.Max(30.0f, tiempoCicloRefSeg);
        if (amr == null) return cicloRef;

        float factorPlano = amr.ObtenerFactorVelocidadOperativaPlana();
        float vVacioEff = Mathf.Max(0.15f, RobotAMR.VelocidadMaximaNominalKMF * factorPlano);

        float peso = (amr.PedidoActual != null && amr.PedidoActual.peso_kg > 0f)
            ? amr.PedidoActual.peso_kg
            : Pedido.PesoReferenciaBaseKg;
        float vCargaEff = Mathf.Max(0.15f, amr.ObtenerVelocidadTransporteParaPeso(peso) * factorPlano);

        RobotAMR.EstadoRobot estado = amr.estadoActual;
        if (estado == RobotAMR.EstadoRobot.Interrumpido)
        {
            estado = amr.TieneCargaFisica ? RobotAMR.EstadoRobot.Transportando : RobotAMR.EstadoRobot.En_Transito;
        }

        float posZ = amr.transform.position.z;
        float zPieRampa = RobotAMR.ZPieRampaCamion;
        float zFinRampa = zPieRampa + RobotAMR.LongitudRampaCamionM;

        switch (estado)
        {
            case RobotAMR.EstadoRobot.En_Transito:
                {
                    float dRest = amr.CalcularDistanciaRestanteObjetivoActual();
                    float tTramoVacio;
                    if (float.IsNaN(dRest) || float.IsInfinity(dRest) || dRest < 0f)
                    {
                        tTramoVacio = cicloRef * 0.30f;
                    }
                    else
                    {
                        float dRampaPendiente = posZ > zPieRampa
                            ? Mathf.Min(dRest, Mathf.Max(0f, Mathf.Min(posZ, zFinRampa) - zPieRampa))
                            : 0f;
                        float dPlana = Mathf.Max(0f, dRest - dRampaPendiente);
                        float fDesc = RobotAMR.CalcularFactorVelocidadRampa(true, false, false, 0f);
                        tTramoVacio = (dPlana / vVacioEff) + (dRampaPendiente / Mathf.Max(0.10f, vVacioEff * fDesc));
                    }

                    float tCarga = amr.EstimarSegundosTramoCargadoRackAMuelle();
                    return tTramoVacio + RobotAMR.DuracionManiobraExtraccionSeg + tCarga + RobotAMR.DuracionManiobraEntregaSeg;
                }
            case RobotAMR.EstadoRobot.Extrayendo:
                {
                    float tExtRest = amr.ObtenerTiempoRestanteExtraccionSeg();
                    float tCarga = amr.EstimarSegundosTramoCargadoRackAMuelle();
                    return tExtRest + tCarga + RobotAMR.DuracionManiobraEntregaSeg;
                }
            case RobotAMR.EstadoRobot.Transportando:
                {
                    float dRest = amr.CalcularDistanciaRestanteObjetivoActual();
                    float tTramoCargado;
                    if (float.IsNaN(dRest) || float.IsInfinity(dRest) || dRest < 0f)
                    {
                        tTramoCargado = cicloRef * 0.50f;
                    }
                    else
                    {
                        float dRampaPendiente = posZ < zFinRampa
                            ? Mathf.Min(dRest, Mathf.Max(0f, zFinRampa - Mathf.Max(posZ, zPieRampa)))
                            : 0f;
                        float dPlana = Mathf.Max(0f, dRest - dRampaPendiente);
                        float fSubida = RobotAMR.CalcularFactorVelocidadRampa(true, true, true, peso);
                        tTramoCargado = (dPlana / vCargaEff) + (dRampaPendiente / Mathf.Max(0.10f, vCargaEff * fSubida));
                    }

                    return tTramoCargado + RobotAMR.DuracionManiobraEntregaSeg;
                }
            case RobotAMR.EstadoRobot.Entregando:
                {
                    return amr.ObtenerTiempoRestanteEntregaSeg();
                }
            default:
                return cicloRef;
        }
    }

    public void ActualizarPredictibilidadSLATurno()
    {
        float horasRestantes = RelojSimuladorTurno.HorasRestantesHastaCierre;
        ObtenerEstadoFlotaReal(out int amrsPisoDisponibles, out _);
        int amrsOperativos = ContarAMRsOperativosInmediatos();
        int flotaEfectiva = Mathf.Clamp(
            flotaEscaladaDual ? Mathf.Min(2, amrsOperativos) : Mathf.Min(1, amrsOperativos),
            0,
            amrsPisoDisponibles);

        float tCicloEffSeg = CalcularTiempoCicloEfectivoSeg(out _);
        TasaRealFlotaPalHora = flotaEfectiva * (3600.0f / Mathf.Max(tCicloEffSeg, 30.0f));

        if (palletsEnColaWMS <= 0)
        {
            ETAColaTurnoHoras = 0f;
            MargenSLATurnoHoras = horasRestantes;
            PredictibilidadSLATurno = EstadoPredictibilidadSLA.Standby;
            ResumenPredictibilidadSLACorto = "STANDBY • 0 PAL";
            return;
        }

        if (flotaEfectiva <= 0 || TasaRealFlotaPalHora <= 0.01f)
        {
            ETAColaTurnoHoras = float.PositiveInfinity;
            MargenSLATurnoHoras = -horasRestantes;
            PredictibilidadSLATurno = EstadoPredictibilidadSLA.EnRiesgo;
            ResumenPredictibilidadSLACorto = "RIESGO • SIN FLOTA";
            return;
        }

        float sumaRemEnVueloSeg = 0f;
        int mActivosEnVuelo = 0;
        float extraRetrocesoPostEntregaSeg = 0f;
        RobotAMR[] flotaUnidades = { robotAMR_01, robotAMR_02, robotAMR_03 };
        for (int i = 0; i < flotaUnidades.Length; i++)
        {
            RobotAMR amr = flotaUnidades[i];
            if (!EstaEnMisionActiva(amr)) continue;

            if (amr.estadoActual == RobotAMR.EstadoRobot.Entregando && amr.EntregaRegistradaEnMisionActual)
            {
                extraRetrocesoPostEntregaSeg = Mathf.Max(extraRetrocesoPostEntregaSeg, amr.ObtenerTiempoRestanteEntregaSeg());
                continue;
            }

            sumaRemEnVueloSeg += EstimarSegundosRestantesPedidoEnVuelo(amr, tCicloEffSeg);
            mActivosEnVuelo++;
        }

        float tEtaSeg;
        if (mActivosEnVuelo > 0)
        {
            int mAplicado = Mathf.Min(mActivosEnVuelo, palletsEnColaWMS);
            int nPend = Mathf.Max(0, palletsEnColaWMS - mAplicado);
            tEtaSeg = (sumaRemEnVueloSeg / mActivosEnVuelo) + ((nPend * tCicloEffSeg) / flotaEfectiva);
        }
        else
        {
            tEtaSeg = extraRetrocesoPostEntregaSeg + ((palletsEnColaWMS * tCicloEffSeg) / flotaEfectiva);
        }

        ETAColaTurnoHoras = Mathf.Max(0f, tEtaSeg / 3600.0f);
        MargenSLATurnoHoras = horasRestantes - ETAColaTurnoHoras;
        string etaTexto = FormatearDuracionHM(ETAColaTurnoHoras);

        if (ETAColaTurnoHoras > horasRestantes)
        {
            PredictibilidadSLATurno = EstadoPredictibilidadSLA.EnRiesgo;
            ResumenPredictibilidadSLACorto = $"RIESGO • ETA {etaTexto}";
        }
        else if (ETAColaTurnoHoras > horasRestantes * 0.85f)
        {
            PredictibilidadSLATurno = EstadoPredictibilidadSLA.Ajustado;
            ResumenPredictibilidadSLACorto = $"AJUST. • ETA {etaTexto}";
        }
        else
        {
            PredictibilidadSLATurno = EstadoPredictibilidadSLA.Viable;
            ResumenPredictibilidadSLACorto = $"SLA OK • ETA {etaTexto}";
        }
    }

    public void EvaluarRiesgoCumplimientoColaEnTurno()
    {
        if (turnoCerrado || operacionDetenidaPorSeguridad || turnoEnFaseCritica) return;

        ActualizarPredictibilidadSLATurno();
        if (palletsEnColaWMS <= 0)
        {
            alertaRiesgoSLAColaReportada = false;
            return;
        }

        float horasRestantes = RelojSimuladorTurno.HorasRestantesHastaCierre;
        float capacidadProyectadaRestante = TasaRealFlotaPalHora * Mathf.Max(0f, horasRestantes);

        if (PredictibilidadSLATurno == EstadoPredictibilidadSLA.EnRiesgo &&
            palletsEnColaWMS > Mathf.CeilToInt(capacidadProyectadaRestante))
        {
            if (!alertaRiesgoSLAColaReportada)
            {
                alertaRiesgoSLAColaReportada = true;
                string hora = RelojSimuladorTurno.HoraActualFormateada;
                DashboardUI.Instance?.RegistrarFeedbackSupervisor(
                    $"[RIESGO SLA — COLA vs TIEMPO RESTANTE ({hora})]: Cola actual {palletsEnColaWMS} pallets excede la proyección de cierre ({capacidadProyectadaRestante:F0} pal estimados en {RelojSimuladorTurno.FormatearDuracionHMS(horasRestantes)} a tasa real de {TasaRealFlotaPalHora:F1} pal/h con η={EficienciaPromedioDual:F1}%). Turno continúa abierto sin interrupción.");
            }
        }
        else if (palletsEnColaWMS <= Mathf.FloorToInt(capacidadProyectadaRestante * 0.90f))
        {
            alertaRiesgoSLAColaReportada = false;
        }
    }

    private List<RegistroSlotInventario> ConstruirListaDisponiblesBalanceada(
        IEnumerable<string> coordenadasPreferidas,
        HashSet<string> excluidos)
    {
        List<RegistroSlotInventario> resultado = new List<RegistroSlotInventario>(inventarioSlotsBodega.Count);
        HashSet<string> agregados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Priorizar primero slots nombrados explícitos presentes en el manifiesto si están disponibles
        if (coordenadasPreferidas != null)
        {
            foreach (string coord in coordenadasPreferidas)
            {
                if (string.IsNullOrWhiteSpace(coord)) continue;
                if (excluidos != null && excluidos.Contains(coord)) continue;
                if (inventarioSlotsBodega.TryGetValue(coord, out RegistroSlotInventario reg) &&
                    reg != null &&
                    reg.Estado == EstadoSlotInventario.Disponible &&
                    agregados.Add(reg.Coordenada))
                {
                    resultado.Add(reg);
                }
            }
        }

        // 2. Reparto balanceado round-robin entre todas las estanterías operativas (E1 -> E2 -> E3 -> E4)
        List<List<RegistroSlotInventario>> colasPorRack = new List<List<RegistroSlotInventario>>(ordenEstantesOperativos.Count);
        int maxLongitud = 0;
        for (int r = 0; r < ordenEstantesOperativos.Count; r++)
        {
            string idRack = ordenEstantesOperativos[r];
            if (!slotsPorEstante.TryGetValue(idRack, out List<RegistroSlotInventario> listaRack)) continue;

            List<RegistroSlotInventario> dispRack = new List<RegistroSlotInventario>(listaRack.Count);
            for (int i = 0; i < listaRack.Count; i++)
            {
                RegistroSlotInventario reg = listaRack[i];
                if (reg == null || reg.Estado != EstadoSlotInventario.Disponible) continue;
                if (excluidos != null && excluidos.Contains(reg.Coordenada)) continue;
                if (agregados.Contains(reg.Coordenada)) continue;
                dispRack.Add(reg);
            }
            if (dispRack.Count > maxLongitud) maxLongitud = dispRack.Count;
            colasPorRack.Add(dispRack);
        }

        for (int idx = 0; idx < maxLongitud; idx++)
        {
            for (int r = 0; r < colasPorRack.Count; r++)
            {
                if (idx < colasPorRack[r].Count)
                {
                    RegistroSlotInventario reg = colasPorRack[r][idx];
                    if (agregados.Add(reg.Coordenada))
                    {
                        resultado.Add(reg);
                    }
                }
            }
        }

        return resultado;
    }

    public bool ValidarYPrepararLoteContraInventario(
        Manifiesto lote,
        int nuevosPallets,
        out List<Pedido> pedidosPreparados,
        out List<RegistroSlotInventario> slotsAReservar,
        out string motivoRechazo,
        out string tituloPopupRechazo)
    {
        pedidosPreparados = null;
        slotsAReservar = null;
        motivoRechazo = string.Empty;
        tituloPopupRechazo = string.Empty;

        if (lote == null || nuevosPallets <= 0)
        {
            tituloPopupRechazo = "Manifiesto inválido";
            motivoRechazo = "[RECHAZO INVENTARIO JSON]: El lote no contiene pallets válidos.";
            return false;
        }

        // Validación estricta del contrato (EXPLICITO 1:1 vs PLANTILLA) sin Clamp silencioso
        if (!TryValidarContratoReglasNegocio(
            lote,
            eraArregloRaiz: false,
            pedidosFallback: plantillaPedidosFisicos,
            exigirCoordenadasEnExplicito: inventarioEstanteriasActivo,
            out TipoContratoManifiesto tipoContrato,
            out string errContrato))
        {
            tituloPopupRechazo = "Contrato JSON inválido";
            string idLoteErr = !string.IsNullOrEmpty(lote.id_lote) ? lote.id_lote : "LOTE-ERP";
            motivoRechazo =
                $"[RECHAZO ATÓMICO JSON — CONTRATO INVÁLIDO] Lote '{idLoteErr}' rechazado completamente.\n" +
                $"{errContrato}\nPolítica Todo-o-Nada: 0 pedidos añadidos y stock existente sin cambios.";
            return false;
        }

        if (!inventarioEstanteriasActivo)
        {
            return true;
        }

        string idLote = !string.IsNullOrEmpty(lote.id_lote) ? lote.id_lote : "LOTE-ERP";
        int disponiblesTotales = StockDisponibleTotal;

        // 1. Verificar existencia de todas las coordenadas/estanterías declaradas en el JSON
        if (lote.pedidos != null)
        {
            for (int i = 0; i < lote.pedidos.Count; i++)
            {
                Pedido p = lote.pedidos[i];
                if (p == null || string.IsNullOrWhiteSpace(p.coordenada_bodega)) continue;

                bool existeSlot = inventarioSlotsBodega.ContainsKey(p.coordenada_bodega);
                bool existeEstante = aliasEstantesOperativos.ContainsKey(p.coordenada_bodega);
                if (!existeSlot && !existeEstante)
                {
                    tituloPopupRechazo = "Coordenada inexistente";
                    motivoRechazo =
                        $"[RECHAZO ATÓMICO JSON — COORDENADA INEXISTENTE] Lote '{idLote}' (+{nuevosPallets} pal) rechazado completamente.\n" +
                        $"La coordenada o estantería '{p.coordenada_bodega}' no existe en las {ordenEstantesOperativos.Count} estanterías operativas.\n" +
                        $"Stock intacto: {disponiblesTotales}/{inventarioSlotsBodega.Count} pallets disponibles | 0 pedidos añadidos a la cola WMS.";
                    return false;
                }
            }
        }

        // 2. Verificar suficiencia global de stock físico disponible
        if (nuevosPallets > disponiblesTotales)
        {
            float cargaRefT = (nuevosPallets * Pedido.PesoReferenciaBaseKg) / 1000f;
            tituloPopupRechazo = "Stock insuficiente en bodega";
            motivoRechazo =
                $"[RECHAZO ATÓMICO JSON — STOCK INSUFICIENTE] Lote '{idLote}' (+{nuevosPallets} pal ≈ {cargaRefT:F1} t base {Pedido.PesoReferenciaBaseKg:F0} kg/pal) rechazado completamente.\n" +
                $"Stock disponible actual: {disponiblesTotales} pallets en {ordenEstantesOperativos.Count} estanterías (Reservados/Tránsito: {StockReservadoOEnTransito} | Entregados: {StockEntregadoTotal} | Merma: {StockMermaTotal}).\n" +
                "Política Todo-o-Nada: 0 pedidos añadidos a la cola WMS y stock existente sin cambios.";
            return false;
        }

        // 3. Simular asignación exacta de slots sin mutar estado hasta superar todas las compuertas
        pedidosPreparados = new List<Pedido>(nuevosPallets);
        slotsAReservar = new List<RegistroSlotInventario>(nuevosPallets);
        HashSet<string> elegidosEnLote = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (tipoContrato == TipoContratoManifiesto.Explicito)
        {
            for (int i = 0; i < lote.pedidos.Count; i++)
            {
                Pedido p = lote.pedidos[i];
                if (!inventarioSlotsBodega.TryGetValue(p.coordenada_bodega, out RegistroSlotInventario regExacto))
                {
                    tituloPopupRechazo = "Coordenada inexistente";
                    motivoRechazo =
                        $"[RECHAZO ATÓMICO JSON — COORDENADA INVÁLIDA] En contrato EXPLICITO la coordenada '{p.coordenada_bodega}' debe corresponder a un slot físico exacto.\n" +
                        "Política Todo-o-Nada: 0 pedidos añadidos y stock existente sin cambios.";
                    pedidosPreparados = null;
                    slotsAReservar = null;
                    return false;
                }

                if (regExacto.Estado != EstadoSlotInventario.Disponible || elegidosEnLote.Contains(regExacto.Coordenada))
                {
                    tituloPopupRechazo = "Stock agotado en coordenada";
                    motivoRechazo =
                        $"[RECHAZO ATÓMICO JSON — SLOT AGOTADO/DUPLICADO] Lote '{idLote}' (+{nuevosPallets} pal) rechazado completamente.\n" +
                        $"La coordenada '{p.coordenada_bodega}' (estantería {regExacto.IdEstante}) no tiene stock libre (estado: {regExacto.Estado}).\n" +
                        "Política Todo-o-Nada: 0 pedidos añadidos y stock existente sin cambios.";
                    pedidosPreparados = null;
                    slotsAReservar = null;
                    return false;
                }

                elegidosEnLote.Add(regExacto.Coordenada);
                slotsAReservar.Add(regExacto);

                pedidosPreparados.Add(new Pedido
                {
                    id_pallet = p.id_pallet,
                    id_pallet_stock = !string.IsNullOrEmpty(p.id_pallet_stock) ? p.id_pallet_stock : regExacto.IdPalletStock,
                    nombre_producto = !string.IsNullOrEmpty(p.nombre_producto) ? p.nombre_producto : regExacto.NombreProducto,
                    codigo_sku = !string.IsNullOrEmpty(p.codigo_sku) ? p.codigo_sku : regExacto.CodigoSKU,
                    peso_kg = p.peso_kg,
                    coordenada_bodega = regExacto.Coordenada
                });
            }
        }
        else
        {
            // PLANTILLA / DEMANDA: distribuir balanceado entre estanterías operativas y heredar PesoRealKg salvo override válido
            List<string> preferidas = new List<string>();
            if (lote.pedidos != null)
            {
                for (int i = 0; i < lote.pedidos.Count; i++)
                {
                    if (lote.pedidos[i] != null && !string.IsNullOrWhiteSpace(lote.pedidos[i].coordenada_bodega))
                    {
                        preferidas.Add(lote.pedidos[i].coordenada_bodega);
                    }
                }
            }

            List<RegistroSlotInventario> disponiblesBalanceados = ConstruirListaDisponiblesBalanceada(preferidas, null);
            if (disponiblesBalanceados.Count < nuevosPallets)
            {
                tituloPopupRechazo = "Stock insuficiente en bodega";
                motivoRechazo =
                    $"[RECHAZO ATÓMICO JSON — STOCK INSUFICIENTE] Lote '{idLote}' solicita {nuevosPallets} pallets, pero solo quedan {disponiblesBalanceados.Count} disponibles. 0 pedidos añadidos.";
                pedidosPreparados = null;
                slotsAReservar = null;
                return false;
            }

            List<Pedido> plantillas = (lote.pedidos != null && lote.pedidos.Count > 0)
                ? lote.pedidos
                : plantillaPedidosFisicos;

            for (int i = 0; i < nuevosPallets; i++)
            {
                RegistroSlotInventario reg = disponiblesBalanceados[i];
                Pedido tpl = (plantillas != null && plantillas.Count > 0)
                    ? plantillas[i % plantillas.Count]
                    : null;

                bool heredaPesoInventario = lote.override_peso_kg <= 0f &&
                                            (lote.usar_peso_inventario || tpl == null || tpl.peso_kg <= 0f);
                float peso = lote.override_peso_kg > 0f
                    ? lote.override_peso_kg
                    : (heredaPesoInventario
                        ? (reg.PesoRealKg > 0f ? reg.PesoRealKg : Pedido.PesoReferenciaBaseKg)
                        : tpl.peso_kg);

                string sku = heredaPesoInventario && !string.IsNullOrEmpty(reg.CodigoSKU)
                    ? reg.CodigoSKU
                    : ((tpl != null && !string.IsNullOrEmpty(tpl.codigo_sku)) ? tpl.codigo_sku : reg.CodigoSKU);
                string nombre = heredaPesoInventario && !string.IsNullOrEmpty(reg.NombreProducto)
                    ? reg.NombreProducto
                    : ((tpl != null && !string.IsNullOrEmpty(tpl.nombre_producto)) ? tpl.nombre_producto : reg.NombreProducto);

                string idPallet = $"PAL-{8491 + indicePedidoActual + colaPedidosPendientesWMS.Count + i}";
                slotsAReservar.Add(reg);
                pedidosPreparados.Add(new Pedido
                {
                    id_pallet = idPallet,
                    id_pallet_stock = reg.IdPalletStock,
                    nombre_producto = !string.IsNullOrEmpty(nombre) ? nombre : "Carga Industrial",
                    codigo_sku = !string.IsNullOrEmpty(sku) ? sku : "SKU-STD",
                    peso_kg = peso,
                    coordenada_bodega = reg.Coordenada
                });
            }
        }

        return true;
    }

    private void ConfirmarReservaAtomicaLote(List<Pedido> pedidosPreparados, List<RegistroSlotInventario> slotsAReservar)
    {
        if (pedidosPreparados == null || slotsAReservar == null) return;
        int n = Mathf.Min(pedidosPreparados.Count, slotsAReservar.Count);
        for (int i = 0; i < n; i++)
        {
            RegistroSlotInventario reg = slotsAReservar[i];
            Pedido ped = pedidosPreparados[i];
            if (reg != null)
            {
                reg.Estado = EstadoSlotInventario.ReservadoEnCola;
                reg.IdPalletAsignado = ped != null ? ped.id_pallet : string.Empty;
            }
            if (ped != null)
            {
                colaPedidosPendientesWMS.Add(ped);
            }
        }
        DashboardUI.Instance?.RefrescarVistaInventarioBodegaSiAbierta();
    }

    public void EvaluarIngestaAutonoma(Manifiesto nuevoLote)
    {
        if (nuevoLote == null)
        {
            UltimaEvaluacionSLA = default;
            return;
        }

        if (turnoCerrado || operacionDetenidaPorSeguridad || turnoEnFaseCritica)
        {
            int solCerrado = (nuevoLote.total_pallets > 0)
                ? nuevoLote.total_pallets
                : (nuevoLote.pedidos != null ? nuevoLote.pedidos.Count : 0);
            RegistrarRegistroLoteTurno(
                nuevoLote.id_lote,
                solCerrado,
                0,
                0f,
                "BLOQUEADO_TURNO_CERRADO",
                "Turno cerrado o detenido por seguridad.");
            GestorAudioSCADA.Instance?.ReproducirBloqueoIngestaJSON();
            DashboardUI.Instance?.RegistrarLog("<color=#EF4444>[INGESTA BLOQUEADA]:</color> Turno cerrado o detenido. Pulse Reiniciar Turno para operar nuevamente.");
            DashboardUI.Instance?.MostrarPopUpExcedeCapacidadActual(0, 0, "Admisión bloqueada");
            NotificarCambioEstadoAdmisionJSON();
            return;
        }

        if ((plantillaPedidosFisicos == null || plantillaPedidosFisicos.Count == 0) &&
            nuevoLote.pedidos != null && nuevoLote.pedidos.Count > 0)
        {
            plantillaPedidosFisicos = new List<Pedido>(nuevoLote.pedidos);
        }

        int nuevosPallets = (nuevoLote.total_pallets > 0)
            ? nuevoLote.total_pallets
            : (nuevoLote.pedidos != null ? nuevoLote.pedidos.Count : 0);

        ObtenerEstadoFlotaReal(out int amrsPisoDisponibles, out bool tieneSoporteDedicado);
        IReceptorMuelleM5 tmsActual = ReceptorMuelleM5;
        bool bloqueoMuelles = tmsActual != null &&
                              (tmsActual.TodosLosMuellesClausuradosPorIncidente() || !tmsActual.TieneAlgunMuelleOperativoSinBloqueoHumano());
        bool bloqueoSoporte = admisionNuevosPedidosBloqueada ||
                              bloqueoMuelles ||
                              (TieneFlotaAsignadaEnEscena() && TotalIncidentesCriticosTurno > 0 &&
                               (contadorFallasHardwareTurno > 0 || !HayUnidadSoporteDisponible()));
        string motivoBloqueoEfec = bloqueoMuelles
            ? (tmsActual.TodosLosMuellesClausuradosPorIncidente()
                ? "Los 3 muelles (01, 02 y 03) están clausurados por incidente."
                : "Sin muelles operativos disponibles (inspección/clausura activa).")
            : motivoBloqueoAdmision;
        float horasRestantesReloj = RelojSimuladorTurno.HorasRestantesHastaCierre;
        float horaOperativaConsulta = RelojSimuladorTurno.DuracionOperativaTurnoHoras - horasRestantesReloj;
        string relojTexto = RelojSimuladorTurno.HoraActualFormateada;

        ResultadoEvaluacionSLA eval = CalcularEvaluacionSLA(
            palletsEnColaWMS,
            nuevosPallets,
            horaOperativaConsulta,
            flotaEscaladaDual,
            amrsPisoDisponibles,
            bloqueoSoporte,
            motivoBloqueoEfec);

        // Validación atómica de inventario físico (coordenadas + stock disponible) antes de admitir el lote
        List<Pedido> pedidosPreparados = null;
        List<RegistroSlotInventario> slotsAReservar = null;
        if (eval.Decision != DecisionAdmisionSLA.Invalido &&
            !ValidarYPrepararLoteContraInventario(
                nuevoLote,
                nuevosPallets,
                out pedidosPreparados,
                out slotsAReservar,
                out string motivoRechazoInventario,
                out string tituloPopupInventario))
        {
            eval.Decision = DecisionAdmisionSLA.Rechazado;
            eval.CupoDisponibleActual = Mathf.Min(eval.CupoDisponibleActual, StockDisponibleTotal);
            eval.FeedbackTecnico = motivoRechazoInventario;
            UltimaEvaluacionSLA = eval;

            RegistrarRegistroLoteTurno(
                nuevoLote.id_lote,
                nuevosPallets,
                0,
                0f,
                "RECHAZADO_INVENTARIO",
                motivoRechazoInventario);
            GestorAudioSCADA.Instance?.ReproducirBloqueoIngestaJSON();
            DashboardUI.Instance?.RegistrarLog($"<color=#EF4444>[INGESTA RECHAZADA — INVENTARIO]:</color> {tituloPopupInventario} (Lote +{nuevosPallets} pal | Stock libre: {StockDisponibleTotal}). Detalle en Buzón.");
            DashboardUI.Instance?.RegistrarFeedbackSupervisor(motivoRechazoInventario);
            DashboardUI.Instance?.MostrarPopUpRechazo($"{tituloPopupInventario}\nStock libre: {StockDisponibleTotal} pal | Solicitados: {nuevosPallets} pal\nDetalle enviado al Buzón del Supervisor.");
            NotificarCambioEstadoAdmisionJSON();
            return;
        }

        float pesoEval = CalcularPesoEvaluacionPedidos(pedidosPreparados, nuevoLote);
        float soc1 = robotAMR_01 != null ? robotAMR_01.bateriaActual : 80.0f;
        RobotAMR.EstadoRobot est1 = robotAMR_01 != null ? robotAMR_01.estadoActual : RobotAMR.EstadoRobot.Inactivo;
        bool deg1 = robotAMR_01 != null && robotAMR_01.EnPotenciaReducidaBateria;

        if (eval.Decision == DecisionAdmisionSLA.Aprobado1AMR && amrsPisoDisponibles >= 2)
        {
            float eta1Lote = CalcularEficienciaUnitariaAMR(pesoEval, soc1, eval.ProyeccionCola, eval.HorasRestantes, 1, est1, deg1);
            float holgura1Lote = CalcularFactorHolguraTemporalSLA(eval.ProyeccionCola, eval.HorasRestantes, 1);
            if (eta1Lote < UmbralEficienciaSegundoAMR || holgura1Lote < (UmbralEficienciaSegundoAMR / 100f))
            {
                eval.Decision = DecisionAdmisionSLA.EscaladoDual2AMRs;
                eval.AMRRequeridos = 2;
                eval.ETAHoras = eval.ProyeccionCola / TasaNominalFisica2AMRs;
            }
        }

        UltimaEvaluacionSLA = eval;

        if (eval.Decision == DecisionAdmisionSLA.Invalido) return;

        if (eval.Decision == DecisionAdmisionSLA.Aprobado1AMR)
        {
            ConfirmarReservaAtomicaLote(pedidosPreparados, slotsAReservar);
            List<Pedido> pedidosTabla = (pedidosPreparados != null && pedidosPreparados.Count > 0)
                ? pedidosPreparados
                : plantillaPedidosFisicos;

            palletsEnColaWMS = eval.ProyeccionCola;
            IdLoteActivoActual = !string.IsNullOrEmpty(nuevoLote.id_lote) ? nuevoLote.id_lote : "SIN_LOTE";
            float pesoRealLote1 = CalcularPesoTotalListaPedidos(pedidosTabla);
            RegistrarRegistroLoteTurno(
                IdLoteActivoActual,
                nuevosPallets,
                nuevosPallets,
                nuevosPallets > 0 ? (pesoRealLote1 / nuevosPallets) : pesoEval,
                "APROBADO_1_AMR",
                string.Empty);
            manifiestoActual = new Manifiesto
            {
                id_lote = nuevoLote.id_lote,
                total_pallets = palletsEnColaWMS,
                peso_total_kg = pesoRealLote1 > 0f ? pesoRealLote1 : (palletsEnColaWMS * Pedido.PesoReferenciaBaseKg),
                pedidos = new List<Pedido>(pedidosTabla)
            };

            RegistrarCoordenadasBodega(pedidosTabla);
            FindFirstObjectByType<GeneradorTablaManifiesto>(FindObjectsInactive.Include)?.AgregarLoteAManifiesto(pedidosTabla, nuevosPallets, palletsEnColaWMS);

            if (!flotaEscaladaDual)
            {
                RefrescarEstadoFlotaEnDashboard();
            }

            if (sesionOperativaIniciada || turnoIniciado)
            {
                turnoIniciado = true;
                DespacharColaDisponible();
            }

            EvaluarEficienciaOperativaYEscalamiento(null, permitirDespachoInmediato: false);

            string detalleSoporte = tieneSoporteDedicado ? "Soporte: AMR-02 (Reserva 80%)" : "Flota activa: 2 AMRs en piso";
            DashboardUI.Instance?.MostrarPopUpEjecutivoSLA(
                "<color=#10B981>APROBADO (1 AMR)</color>",
                $"Lote: +{nuevosPallets} | Cola: {eval.ProyeccionCola} pal (SLA: {TasaNominalFisica1AMR:F1} pal/h | {relojTexto}, {RelojSimuladorTurno.FormatearDuracionHMS(eval.HorasRestantes)} rest.)\nPiso: AMR-01 | {detalleSoporte} | ETA: {eval.ETAHoras:F2} h",
                4.5f
            );
            DashboardUI.Instance?.RegistrarLog($"<color=#10B981>[SLA ADMISIÓN]:</color> Aprobado +{nuevosPallets} pallets a las {relojTexto} (Cola WMS: {eval.ProyeccionCola}). Operación 1 AMR (ETA: {eval.ETAHoras:F2}h).");
            GestorAudioSCADA.Instance?.ReproducirIngresoPermitidoJSON();
            NotificarCambioEstadoAdmisionJSON();
        }
        else if (eval.Decision == DecisionAdmisionSLA.EscaladoDual2AMRs)
        {
            ConfirmarReservaAtomicaLote(pedidosPreparados, slotsAReservar);
            List<Pedido> pedidosTabla = (pedidosPreparados != null && pedidosPreparados.Count > 0)
                ? pedidosPreparados
                : plantillaPedidosFisicos;

            palletsEnColaWMS = eval.ProyeccionCola;
            flotaEscaladaDual = true;
            IdLoteActivoActual = !string.IsNullOrEmpty(nuevoLote.id_lote) ? nuevoLote.id_lote : "SIN_LOTE";
            float pesoRealLote2 = CalcularPesoTotalListaPedidos(pedidosTabla);
            RegistrarRegistroLoteTurno(
                IdLoteActivoActual,
                nuevosPallets,
                nuevosPallets,
                nuevosPallets > 0 ? (pesoRealLote2 / nuevosPallets) : pesoEval,
                "ESCALADO_DUAL_2_AMR",
                string.Empty);
            manifiestoActual = new Manifiesto
            {
                id_lote = nuevoLote.id_lote,
                total_pallets = palletsEnColaWMS,
                peso_total_kg = pesoRealLote2 > 0f ? pesoRealLote2 : (palletsEnColaWMS * Pedido.PesoReferenciaBaseKg),
                pedidos = new List<Pedido>(pedidosTabla)
            };

            RegistrarCoordenadasBodega(pedidosTabla);
            FindFirstObjectByType<GeneradorTablaManifiesto>(FindObjectsInactive.Include)?.AgregarLoteAManifiesto(pedidosTabla, nuevosPallets, palletsEnColaWMS);

            ActivarUnidadDisponibleDesdeBanca(robotAMR_02);
            RefrescarEstadoFlotaEnDashboard();

            if (sesionOperativaIniciada || turnoIniciado)
            {
                turnoIniciado = true;
                DespacharColaDisponible();
            }

            Pedido referenciaLote = pesoEval > 0f ? new Pedido { peso_kg = pesoEval } : null;
            EvaluarEficienciaOperativaYEscalamiento(referenciaLote, permitirDespachoInmediato: false);

            string tituloDual = tieneSoporteDedicado
                ? "<color=#38BDF8>ESCALADO DUAL (2 AMRs + AMR-03)</color>"
                : "<color=#38BDF8>FLOTA DUAL ACTIVA (2 AMRs REALES)</color>";
            string detalleSoporteDual = tieneSoporteDedicado ? " | Soporte: AMR-03" : " (Sin 3.er AMR de reserva)";
            DashboardUI.Instance?.MostrarPopUpEjecutivoSLA(
                tituloDual,
                $"Cola: {eval.ProyeccionCola} pal | SLA Dual: {TasaNominalFisica2AMRs:F1} pal/h ({relojTexto}, {RelojSimuladorTurno.FormatearDuracionHMS(eval.HorasRestantes)} rest.)\nPiso: AMR-01 + AMR-02 activos{detalleSoporteDual} | ETA: {eval.ETAHoras:F2} h",
                4.5f
            );
            DashboardUI.Instance?.RegistrarLog($"<color=#38BDF8>[SLA ESCALAMIENTO]:</color> Despacho dual activado a las {relojTexto} (AMR-01 + AMR-02 en piso{(tieneSoporteDedicado ? ", AMR-03 soporte" : string.Empty)}). Cola WMS: {eval.ProyeccionCola} pallets (ETA: {eval.ETAHoras:F2}h).");
            GestorAudioSCADA.Instance?.ReproducirIngresoPermitidoJSON();
            NotificarCambioEstadoAdmisionJSON();
        }
        else
        {
            bool esBloqueo = admisionNuevosPedidosBloqueada || amrsPisoDisponibles == 0 || eval.CupoDisponibleActual <= 0;
            RegistrarRegistroLoteTurno(
                nuevoLote.id_lote,
                nuevosPallets,
                0,
                0f,
                esBloqueo ? "BLOQUEADO_SLA" : "RECHAZADO_SLA",
                eval.FeedbackTecnico);
            GestorAudioSCADA.Instance?.ReproducirBloqueoIngestaJSON();
            string avisoTerminal = esBloqueo
                ? "<color=#F59E0B>[INGESTA BLOQUEADA]:</color> Sin margen disponible o soporte bloqueado. Detalle en Buzón."
                : $"<color=#EF4444>[INGESTA RECHAZADA]:</color> Lote +{nuevosPallets} pal excede capacidad actual (cupo: {eval.CupoDisponibleActual} pal). Detalle en Buzón.";

            DashboardUI.Instance?.RegistrarLog(avisoTerminal);
            DashboardUI.Instance?.RegistrarFeedbackSupervisor(eval.FeedbackTecnico);

            if (eval.CupoDisponibleActual > 0)
            {
                DashboardUI.Instance?.MostrarPopUpExcedeCapacidadActual(eval.CupoDisponibleActual, nuevosPallets);
            }
            else
            {
                DashboardUI.Instance?.MostrarPopUpExcedeCapacidadActual(0, nuevosPallets, "Admisión bloqueada");
            }

            NotificarCambioEstadoAdmisionJSON();
        }
    }

    private void RegistrarCoordenadasBodega(List<Pedido> pedidos)
    {
        if (pedidos == null) return;
        foreach (var pedido in pedidos)
        {
            if (pedido != null && !string.IsNullOrEmpty(pedido.coordenada_bodega) && !directorioBodega.ContainsKey(pedido.coordenada_bodega))
            {
                if (inventarioSlotsBodega.TryGetValue(pedido.coordenada_bodega, out RegistroSlotInventario reg) && reg != null && reg.SlotTransform != null)
                {
                    directorioBodega[pedido.coordenada_bodega] = reg.SlotTransform;
                }
                else
                {
                    GameObject destino = GameObject.Find(pedido.coordenada_bodega);
                    if (destino != null) directorioBodega.Add(pedido.coordenada_bodega, destino.transform);
                }
            }
        }
    }

    public bool ValidarYAutorizarReanudacionISO(RobotAMR robotAfectado, GameObject obstaculo)
    {
        if (robotAfectado == null) return false;

        bool galiboLibre = (obstaculo == null || !obstaculo.activeInHierarchy || obstaculo.transform.position.y >= 3.00f);
        if (!galiboLibre) return false;

        Vector3 origenCast = robotAfectado.transform.position + Vector3.up * 0.55f;
        Vector3 halfExtents = new Vector3(0.42f, 0.35f, 0.15f);
        Vector3 dirFrente = robotAfectado.transform.forward;
        bool carrilBloqueado = false;

        RaycastHit[] hits = Physics.BoxCastAll(
            origenCast,
            halfExtents,
            dirFrente,
            robotAfectado.transform.rotation,
            2.8f,
            robotAfectado.capaObstaculos,
            QueryTriggerInteraction.Ignore
        );

        if (hits != null)
        {
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null) continue;
                if (c.transform.IsChildOf(robotAfectado.transform)) continue;
                if (obstaculo != null && (c.gameObject == obstaculo || c.transform.IsChildOf(obstaculo.transform)))
                {
                    if (obstaculo.transform.position.y >= 3.00f) continue;
                }
                if (c.name.Contains("Suelo") || c.name.Contains("Floor") || c.bounds.max.y <= robotAfectado.transform.position.y + 0.05f)
                {
                    continue;
                }
                carrilBloqueado = true;
                break;
            }
        }

        if (carrilBloqueado) return false;

        Debug.Log("<color=#10B981>[FLUJO]: 5. Gálibo y carril verificados por EVE. Autorizando reanudación.</color>");
        DashboardUI.Instance?.RegistrarLog("<color=#10B981>[EVE -> " + robotAfectado.idRobot + "]</color> Gálibo vertical despejado (>3.00m). Vía libre verificada.");
        robotAfectado.ReanudarTrasDespejeLiDAR();
        return true;
    }

    private IEnumerator ProtocoloDespejeAutonomoISO(RobotAMR robotAfectado, GameObject obstaculoDetectado)
    {
        despachandoDespejeISO = true;

        string idRobot = robotAfectado != null ? robotAfectado.idRobot : "AMR";
        GameObject obstaculoObjetivo = obstaculoPasilloISO != null ? obstaculoPasilloISO : obstaculoDetectado;
        DashboardUI.Instance?.RegistrarLog($"<color=#EF4444>[ISO 3691-4 CAT. 3]:</color> Bloqueo frontal LiDAR. {idRobot} en parada de proteccion. EVE gestionando despeje...");

        if (dronMantenimiento != null && obstaculoObjetivo != null)
        {
            yield return StartCoroutine(dronMantenimiento.EjecutarMisionDespeje(
                obstaculoObjetivo,
                () => ValidarYAutorizarReanudacionISO(robotAfectado, obstaculoObjetivo)
            ));

            if (robotAfectado != null && robotAfectado.estadoActual == RobotAMR.EstadoRobot.Interrumpido)
            {
                ValidarYAutorizarReanudacionISO(robotAfectado, obstaculoObjetivo);
            }
        }
        else
        {
            if (obstaculoObjetivo != null && obstaculoObjetivo.activeSelf)
            {
                obstaculoObjetivo.SetActive(false);
            }
            ValidarYAutorizarReanudacionISO(robotAfectado, obstaculoObjetivo);
        }

        despachandoDespejeISO = false;
    }
}
