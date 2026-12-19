using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct RegistroEventoProductividad
{
    public int Indice;
    public string HoraTurno;
    public string Fuente;
    public string Categoria;
    public string Severidad;
    public string Entidad;
    public string Mensaje;
}

[Serializable]
public struct RegistroLoteTurno
{
    public string HoraTurno;
    public string IdLote;
    public int PalletsSolicitados;
    public int PalletsAdmitidos;
    public float PesoPromedioKg;
    public string Decision;
    public string Motivo;
}

[Serializable]
public class MetricasUnidadAMR
{
    public int PalletsEntregados;
    public float PesoMovidoKg;
    public float DistanciaVacioM;
    public float DistanciaCargadoM;
    public float EnergiaConsumidaWh;
    public int ConteoRecargas;
    public int ConteoEntradasBajo20;
    public float TiempoProductivoSeg;
    public float TiempoRecargaSeg;
    public float TiempoBancaSeg;
    public float TiempoInactivoLibreSeg;
    public float TiempoBloqueoMutexSeg;
    public float TiempoBloqueoVdaLidarSeg;
    public float TiempoBloqueoMuelleSeg;
    public float TiempoIndisponibleSeg;
    public float SoCInicialPct = 80.0f;
    public float TiempoCicloTotalSeg;
    public float TiempoCicloMinSeg;
    public float TiempoCicloMaxSeg;
    public readonly List<float> DuracionesCiclosSeg = new List<float>();
    public double EficienciaPonderadaSuma;
    public double EficienciaPonderadaPesoSeg;

    public float TiempoBloqueoTotalSeg => TiempoBloqueoMutexSeg + TiempoBloqueoVdaLidarSeg + TiempoBloqueoMuelleSeg;

    public void Reiniciar(float socInicial)
    {
        PalletsEntregados = 0;
        PesoMovidoKg = 0f;
        DistanciaVacioM = 0f;
        DistanciaCargadoM = 0f;
        EnergiaConsumidaWh = 0f;
        ConteoRecargas = 0;
        ConteoEntradasBajo20 = 0;
        TiempoProductivoSeg = 0f;
        TiempoRecargaSeg = 0f;
        TiempoBancaSeg = 0f;
        TiempoInactivoLibreSeg = 0f;
        TiempoBloqueoMutexSeg = 0f;
        TiempoBloqueoVdaLidarSeg = 0f;
        TiempoBloqueoMuelleSeg = 0f;
        TiempoIndisponibleSeg = 0f;
        SoCInicialPct = socInicial;
        TiempoCicloTotalSeg = 0f;
        TiempoCicloMinSeg = 0f;
        TiempoCicloMaxSeg = 0f;
        DuracionesCiclosSeg.Clear();
        EficienciaPonderadaSuma = 0d;
        EficienciaPonderadaPesoSeg = 0d;
    }

    public void RegistrarEntrega(float pesoKg, float duracionCicloSeg)
    {
        PalletsEntregados++;
        if (pesoKg > 0f)
        {
            PesoMovidoKg += pesoKg;
        }

        if (duracionCicloSeg > 0f)
        {
            TiempoCicloTotalSeg += duracionCicloSeg;
            DuracionesCiclosSeg.Add(duracionCicloSeg);
            if (TiempoCicloMinSeg <= 0f || duracionCicloSeg < TiempoCicloMinSeg)
            {
                TiempoCicloMinSeg = duracionCicloSeg;
            }
            if (duracionCicloSeg > TiempoCicloMaxSeg)
            {
                TiempoCicloMaxSeg = duracionCicloSeg;
            }
        }
    }

    public void AcumularMuestraEficiencia(float efPct, float dt)
    {
        if (dt <= 0f || float.IsNaN(efPct) || float.IsInfinity(efPct)) return;
        EficienciaPonderadaSuma += Mathf.Clamp(efPct, 0f, 100f) * (double)dt;
        EficienciaPonderadaPesoSeg += dt;
    }

    public float ObtenerTiempoCicloPromedioSeg()
    {
        return PalletsEntregados > 0 ? (TiempoCicloTotalSeg / PalletsEntregados) : 0f;
    }

    public float ObtenerTiempoCicloP95Seg()
    {
        return CalcularPercentil95(DuracionesCiclosSeg);
    }

    public float ObtenerEficienciaPromedioPct(float fallback)
    {
        return EficienciaPonderadaPesoSeg > 0.001d
            ? (float)(EficienciaPonderadaSuma / EficienciaPonderadaPesoSeg)
            : fallback;
    }

    public static float CalcularPercentil95(List<float> muestras)
    {
        if (muestras == null || muestras.Count == 0) return 0f;
        List<float> ordenadas = new List<float>(muestras);
        ordenadas.Sort();
        int idx = Mathf.Clamp(Mathf.CeilToInt(ordenadas.Count * 0.95f) - 1, 0, ordenadas.Count - 1);
        return ordenadas[idx];
    }
}

[Serializable]
public struct ResultadoExportacionProductividad
{
    public string RunId;
    public string CarpetaCorrida;
    public string RutaResumenTurnoCSV;
    public string RutaFlotaUnidadesCSV;
    public string RutaDetalleCiclosCSV;
    public string RutaEventosBuzonCSV;
    public string RutaResumenJSON;
    public string RutaHistoricoTurnosCSV;
    public int TotalFilasExportadas;
    public int PalletsEntregados;
    public int TotalEventos;
}

[Serializable]
public class ResumenUnidadJsonDTO
{
    public string id_robot;
    public string estado_final;
    public string tipo_falla_final;
    public int pallets_entregados;
    public float peso_movido_kg;
    public float distancia_vacio_m;
    public float distancia_cargado_m;
    public float tiempo_ciclo_prom_seg;
    public float eficiencia_op_prom_pct;
    public float soc_inicial_pct;
    public float soc_final_pct;
    public float energia_consumida_wh;
    public int conteo_recargas;
    public int conteo_entradas_bajo_20;
    public float tiempo_productivo_seg;
    public float tiempo_recarga_seg;
    public float tiempo_banca_seg;
    public float tiempo_bloqueo_mutex_seg;
    public float tiempo_bloqueo_vda_lidar_seg;
    public float tiempo_bloqueo_muelle_seg;
    public float tiempo_indisponible_seg;
}

[Serializable]
public class ResumenMuelleJsonDTO
{
    public int numero_muelle;
    public bool muelle_activo;
    public int id_camion_secuencial;
    public int estibas_actuales;
    public float peso_actual_kg;
    public bool sellado;
    public bool inspeccion_humana;
    public bool clausurado_por_incidente;
    public string motivo_clausura;
    public float tiempo_clausurado_seg;
    public float tiempo_inspeccion_seg;
}

[Serializable]
public class ResumenCorridaJsonDTO
{
    public string run_id;
    public string motivo_exportacion;
    public string fecha_exportacion_iso;
    public string escena;
    public string hora_inicio_turno;
    public string hora_fin_turno;
    public float horas_operadas;
    public float horas_restantes_cierre;
    public bool turno_cerrado;
    public string causa_cierre_turno;
    public bool admision_bloqueada;
    public string motivo_bloqueo_admision;
    public int lotes_admitidos;
    public int lotes_rechazados;
    public int pallets_admitidos_total;
    public int pallets_entregados;
    public int pallets_pendientes_cierre;
    public int pallets_en_pasillo_cierre;
    public float pct_cumplimiento_cola;
    public int stock_inicial;
    public int stock_restante;
    public int stock_en_rack;
    public int stock_reservado;
    public int stock_en_transito;
    public int stock_entregado;
    public int stock_merma;
    public bool balance_inventario_ok;
    public float throughput_real_pal_h;
    public float tasa_teorica_flota_pal_h;
    public float eta_cola_final_h;
    public float margen_sla_final_h;
    public string estado_predictibilidad_sla;
    public float tiempo_ciclo_prom_seg;
    public float tiempo_ciclo_p95_seg;
    public float peso_total_despachado_kg;
    public float peso_prom_pallet_kg;
    public float eficiencia_op_prom_turno_pct;
    public float eficiencia_op_cierre_pct;
    public float pct_tiempo_modo_dual;
    public float pct_tiempo_productivo_flota;
    public float pct_tiempo_espera_bloqueo;
    public float pct_tiempo_recarga;
    public float energia_consumida_total_wh;
    public int recargas_inductivas_total;
    public int camiones_despachados_total;
    public int convoyes_renovados;
    public int clausuras_muelle_total;
    public float tiempo_muelles_clausurados_seg;
    public int inspecciones_humanas_total;
    public int descargas_criticas_3pct;
    public int fallas_hw_irrecuperables;
    public int intervenciones_dron_total;
    public int dron_despejes_pasillo;
    public int dron_rescates_amr;
    public int dron_traslados_zona_tecnica;
    public float dron_tiempo_vuelo_seg;
    public int alertas_buzon_total;
    public List<ResumenUnidadJsonDTO> unidades = new List<ResumenUnidadJsonDTO>();
    public List<ResumenMuelleJsonDTO> muelles = new List<ResumenMuelleJsonDTO>();
    public List<RegistroLoteTurno> lotes = new List<RegistroLoteTurno>();
}

public static class ClasificadorEventosProductividad
{
    public static void ClasificarEventoSCADA(
        string mensajeLimpio,
        string fuentePorDefecto,
        out string fuente,
        out string categoria,
        out string severidad,
        out string entidad)
    {
        bool esBuzon = string.Equals(fuentePorDefecto, "BUZON_SUPERVISOR", StringComparison.Ordinal);
        fuente = string.IsNullOrEmpty(fuentePorDefecto) ? "EVE" : fuentePorDefecto;
        categoria = "OPERACION";
        severidad = "INFO";
        entidad = ExtraerEntidad(mensajeLimpio);

        if (string.IsNullOrEmpty(mensajeLimpio)) return;

        string upper = mensajeLimpio.ToUpperInvariant();

        if (upper.Contains("BLOQUEO TOTAL DE MUELLES") || upper.Contains("TMS CLAUSURA MUELLE") || upper.Contains("CONTINGENCIA MUELLE"))
        {
            fuente = esBuzon ? "BUZON_SUPERVISOR" : "TMS";
            categoria = "MUELLE";
            severidad = "CRIT";
        }
        else if (upper.Contains("[TMS"))
        {
            fuente = esBuzon ? "BUZON_SUPERVISOR" : "TMS";
            categoria = "MUELLE";
            severidad = upper.Contains("BLOQUEO") || upper.Contains("INSPECCIÓN") ? "WARN" : "INFO";
        }
        else if (upper.Contains("[MATRIZ LIFO"))
        {
            fuente = esBuzon ? "BUZON_SUPERVISOR" : "TMS";
            categoria = "MUELLE";
            severidad = "INFO";
        }
        else if (upper.Contains("SE CIERRA TURNO") || upper.Contains("CIERRE TOTAL DE TURNO"))
        {
            fuente = esBuzon ? "BUZON_SUPERVISOR" : "EVE";
            categoria = "CIERRE";
            severidad = upper.Contains("0 AMRS") || upper.Contains("CRÍTICA") ? "CRIT" : "WARN";
        }
        else if (upper.Contains("RAMA A") || upper.Contains("COLAPSO <=3%") || upper.Contains("COLAPSO BMS") || upper.Contains("FALLA HW") || upper.Contains("DAÑADO"))
        {
            fuente = esBuzon ? "BUZON_SUPERVISOR" : "AMR";
            categoria = "FALLA_HW";
            severidad = "CRIT";
        }
        else if (upper.Contains("[BMS") || upper.Contains("CARGA INDUCTIVA") || upper.Contains("RELEVO"))
        {
            fuente = esBuzon ? "BUZON_SUPERVISOR" : "AMR";
            categoria = "BATERIA";
            severidad = upper.Contains("<20%") || upper.Contains("ALERTA") ? "WARN" : "INFO";
        }
        else if (upper.Contains("[RIESGO SLA") || upper.Contains("[SLA") || upper.Contains("[INGESTA RECHAZADA") || upper.Contains("[INGESTA BLOQUEADA"))
        {
            fuente = esBuzon ? "BUZON_SUPERVISOR" : "EVE";
            categoria = "SLA";
            severidad = (upper.Contains("RECHAZAD") || upper.Contains("BLOQUEAD") || upper.Contains("RIESGO SLA")) ? "WARN" : "INFO";
        }
        else if (upper.Contains("[EFICIENCIA"))
        {
            fuente = esBuzon ? "BUZON_SUPERVISOR" : "EVE";
            categoria = "EFICIENCIA";
            severidad = upper.Contains("BAJA") || upper.Contains("<78%") ? "WARN" : "INFO";
        }
        else if (upper.Contains("[DRON") || upper.Contains("OBSTÁCULO") || upper.Contains("RESCATE"))
        {
            fuente = esBuzon ? "BUZON_SUPERVISOR" : "DRON";
            categoria = "DRON";
            severidad = upper.Contains("RESCATE") || upper.Contains("OBSTÁCULO") ? "WARN" : "INFO";
        }
        else if (upper.Contains("[EXPORTACIÓN CSV") || upper.Contains("[INFORME PRODUCTIVIDAD"))
        {
            fuente = esBuzon ? "BUZON_SUPERVISOR" : "EVE";
            categoria = "REPORTE";
            severidad = "INFO";
        }
    }

    private static string ExtraerEntidad(string mensaje)
    {
        if (string.IsNullOrEmpty(mensaje)) return "PLANTA";
        if (mensaje.Contains("AMR-01")) return "AMR-01";
        if (mensaje.Contains("AMR-02")) return "AMR-02";
        if (mensaje.Contains("AMR-03")) return "AMR-03";
        if (mensaje.Contains("Muelle_Camion_01") || mensaje.Contains("Muelle 01") || mensaje.Contains("MUELLE 01") || mensaje.Contains("CAMIÓN 1")) return "MUELLE-01";
        if (mensaje.Contains("Muelle_Camion_02") || mensaje.Contains("Muelle 02") || mensaje.Contains("MUELLE 02") || mensaje.Contains("CAMIÓN 2")) return "MUELLE-02";
        if (mensaje.Contains("Muelle_Camion_03") || mensaje.Contains("Muelle 03") || mensaje.Contains("MUELLE 03") || mensaje.Contains("CAMIÓN 3")) return "MUELLE-03";
        if (mensaje.Contains("Dron") || mensaje.Contains("DRON")) return "DRON";
        return "PLANTA";
    }
}
