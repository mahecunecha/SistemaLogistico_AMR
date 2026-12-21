using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Exporta el paquete normalizado de productividad y trazabilidad del turno del gemelo digital:
/// resumen_turno.csv, flota_unidades.csv, detalle_ciclos_estibas.csv, eventos_y_buzon.csv,
/// resumen_corrida.json e historico_turnos.csv acumulado en formato RFC 4180 (UTF-8 con BOM).
/// </summary>
public static class ExportadorTelemetriaCSV
{
    private static readonly Encoding Utf8ConBom = new UTF8Encoding(true);
    private static readonly Encoding Utf8SinBom = new UTF8Encoding(false);

    private static readonly string[] ColumnasResumenTurno =
    {
        "run_id",
        "motivo_exportacion",
        "fecha_exportacion_iso",
        "escena",
        "hora_inicio_turno",
        "hora_fin_turno",
        "horas_operadas",
        "horas_restantes_cierre",
        "turno_cerrado",
        "causa_cierre_turno",
        "admision_bloqueada",
        "motivo_bloqueo_admision",
        "lotes_admitidos",
        "lotes_rechazados",
        "pallets_admitidos_total",
        "pallets_rechazados_total",
        "pallets_entregados",
        "pallets_pendientes_cierre",
        "pallets_en_pasillo_cierre",
        "pct_cumplimiento_cola",
        "stock_inicial",
        "stock_restante",
        "throughput_real_pal_h",
        "tasa_teorica_flota_pal_h",
        "eta_cola_final_h",
        "margen_sla_final_h",
        "estado_predictibilidad_sla",
        "tiempo_ciclo_prom_seg",
        "tiempo_ciclo_p95_seg",
        "peso_total_despachado_kg",
        "peso_prom_pallet_kg",
        "eficiencia_op_prom_turno_pct",
        "eficiencia_op_cierre_pct",
        "pct_tiempo_modo_dual",
        "pct_tiempo_productivo_flota",
        "pct_tiempo_espera_bloqueo",
        "pct_tiempo_recarga",
        "energia_consumida_total_wh",
        "recargas_inductivas_total",
        "camiones_despachados_total",
        "convoyes_renovados",
        "clausuras_muelle_total",
        "tiempo_muelles_clausurados_seg",
        "inspecciones_humanas_total",
        "descargas_criticas_3pct",
        "fallas_hw_irrecuperables",
        "intervenciones_dron_total",
        "dron_despejes_pasillo",
        "dron_rescates_amr",
        "dron_traslados_zona_tecnica",
        "dron_tiempo_vuelo_seg",
        "alertas_buzon_total",
        "stock_en_rack",
        "stock_reservado",
        "stock_en_transito",
        "stock_entregado",
        "stock_merma",
        "balance_inventario_ok"
    };

    public static string ResolverDirectorioBaseReportes(string directorioBasePersonalizado = null)
    {
        string defecto = Path.Combine(Application.persistentDataPath, "Reportes_SCADA");
        if (string.IsNullOrWhiteSpace(directorioBasePersonalizado))
        {
            return defecto;
        }

        try
        {
            string candidatoFull = Path.GetFullPath(directorioBasePersonalizado.Trim())
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string dataPathFull = Path.GetFullPath(Application.dataPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            bool dentroDeAssets =
                string.Equals(candidatoFull, dataPathFull, StringComparison.OrdinalIgnoreCase) ||
                candidatoFull.StartsWith(dataPathFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                candidatoFull.StartsWith(dataPathFull + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

            if (dentroDeAssets)
            {
                Debug.LogWarning($"[ExportadorProductividad]: Ruta personalizada '{directorioBasePersonalizado}' bloqueada por encontrarse dentro de Assets/. Usando '{defecto}'.");
                return defecto;
            }

            return candidatoFull;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[ExportadorProductividad]: Ruta personalizada inválida ('{directorioBasePersonalizado}'): {ex.Message}. Usando '{defecto}'.");
            return defecto;
        }
    }

    public static string ExportarReporteTurnoCSV(out int totalFilasExportadas)
    {
        ResultadoExportacionProductividad resultado = ExportarPaqueteProductividad(
            out totalFilasExportadas,
            motivoDisparo: "MANUAL_HUD");
        return resultado.RutaResumenTurnoCSV;
    }

    public static bool EsUnidadActivaEnPiso(RobotManagerEVE eve, RobotAMR amr)
    {
        if (amr == null || !amr.gameObject.activeInHierarchy) return false;
        if (eve != null && amr == eve.robotAMR_03 && !eve.PuedeOperarAMR03EnPista()) return false;
        return amr.EsRecuperableEnTurno && !amr.EnReservaBanca;
    }

    public static int ContarAMRsActivosEnPiso(RobotManagerEVE eve)
    {
        if (eve == null) return 0;
        int activos = 0;
        if (EsUnidadActivaEnPiso(eve, eve.robotAMR_01)) activos++;
        if (EsUnidadActivaEnPiso(eve, eve.robotAMR_02)) activos++;
        if (EsUnidadActivaEnPiso(eve, eve.robotAMR_03)) activos++;
        return activos;
    }

    public static ResultadoExportacionProductividad ExportarPaqueteProductividad(
        out int totalFilasExportadas,
        string motivoDisparo = "MANUAL_HUD",
        string directorioBasePersonalizado = null,
        bool registrarEnHistorico = true,
        bool notificarUI = true)
    {
        totalFilasExportadas = 0;
        CultureInfo inv = CultureInfo.InvariantCulture;

        RobotManagerEVE eve = RobotManagerEVE.Instance != null
            ? RobotManagerEVE.Instance
            : UnityEngine.Object.FindFirstObjectByType<RobotManagerEVE>(FindObjectsInactive.Include);

        ModuloDespachoTMS tms = ModuloDespachoTMS.Instance != null
            ? ModuloDespachoTMS.Instance
            : UnityEngine.Object.FindFirstObjectByType<ModuloDespachoTMS>(FindObjectsInactive.Include);

        DashboardUI dashboard = DashboardUI.Instance != null
            ? DashboardUI.Instance
            : UnityEngine.Object.FindFirstObjectByType<DashboardUI>(FindObjectsInactive.Include);

        DronMantenimiento dron = (eve != null && eve.dronMantenimiento != null)
            ? eve.dronMantenimiento
            : UnityEngine.Object.FindFirstObjectByType<DronMantenimiento>(FindObjectsInactive.Include);

        string runId = (eve != null && !string.IsNullOrWhiteSpace(eve.RunIdActual))
            ? eve.RunIdActual.Trim()
            : (eve != null
                ? eve.GenerarNuevoRunId()
                : $"RUN_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N").Substring(0, 4).ToUpperInvariant()}");

        string motivoNorm = string.IsNullOrWhiteSpace(motivoDisparo) ? "MANUAL_HUD" : motivoDisparo.Trim();
        string carpetaBase = ResolverDirectorioBaseReportes(directorioBasePersonalizado);
        string carpetaCorrida = Path.Combine(carpetaBase, SanitizarNombreCarpeta(runId));
        Directory.CreateDirectory(carpetaBase);
        Directory.CreateDirectory(carpetaCorrida);

        string rutaResumenTurno = Path.Combine(carpetaCorrida, "resumen_turno.csv");
        string rutaFlotaUnidades = Path.Combine(carpetaCorrida, "flota_unidades.csv");
        string rutaDetalleCiclos = Path.Combine(carpetaCorrida, "detalle_ciclos_estibas.csv");
        string rutaEventosBuzon = Path.Combine(carpetaCorrida, "eventos_y_buzon.csv");
        string rutaResumenJson = Path.Combine(carpetaCorrida, "resumen_corrida.json");
        string rutaHistoricoTurnos = Path.Combine(carpetaBase, "historico_turnos.csv");

        string fechaIso = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", inv);
        string nombreEscena = SceneManager.GetActiveScene().IsValid() ? SceneManager.GetActiveScene().name : "Bodega_TurnoNocturno";
        string horaInicio = (eve != null && !string.IsNullOrEmpty(eve.HoraInicioTurnoTexto))
            ? eve.HoraInicioTurnoTexto
            : "18:00:00";
        string horaFin = RelojSimuladorTurno.HoraActualFormateada;
        float horasOperadas = eve != null ? eve.horaTurnoActual : RelojSimuladorTurno.HorasTranscurridas;
        float horasRestantes = RelojSimuladorTurno.HorasRestantesHastaCierre;

        bool turnoCerrado = eve != null && eve.turnoCerrado;
        string causaCierre = eve != null ? (eve.motivoCierreTurno ?? string.Empty) : string.Empty;
        bool admisionBloqueada = eve != null && eve.admisionNuevosPedidosBloqueada;
        string motivoBloqueoAdmision = eve != null ? (eve.motivoBloqueoAdmision ?? string.Empty) : string.Empty;

        int lotesAdmitidos = eve != null ? eve.TotalLotesAdmitidosTurno : 0;
        int lotesRechazados = eve != null ? eve.TotalLotesRechazadosTurno : 0;
        int palletsAdmitidosTotal = eve != null ? eve.TotalPalletsAdmitidosTurno : 0;
        int palletsRechazadosTotal = eve != null ? eve.TotalPalletsRechazadosTurno : 0;
        int palletsEntregados = eve != null
            ? eve.palletsCompletadosTurno
            : (tms != null && tms.HistorialEstibasTurno != null ? tms.HistorialEstibasTurno.Count : 0);
        int palletsPendientesCierre = eve != null ? eve.palletsEnColaWMS : 0;
        int palletsEnPasilloCierre = eve != null ? eve.CantidadPalletsEnPasillo : 0;
        int universoCola = palletsEntregados + palletsPendientesCierre;
        float pctCumplimientoCola = universoCola > 0
            ? (palletsEntregados * 100f) / universoCola
            : (palletsAdmitidosTotal > 0 ? 100f : 0f);

        int stockInicial = eve != null ? eve.StockInicialTurno : 0;
        int stockRestante = eve != null ? eve.StockDisponibleTotal : 0;
        if (stockInicial <= 0 && eve != null)
        {
            stockInicial = eve.CapacidadTotalInventarioSlots;
        }
        RobotManagerEVE.BalanceInventarioTurno balanceInv = eve != null
            ? eve.ObtenerBalanceInventarioTurno()
            : default;
        if (eve != null && eve.InventarioEstanteriasActivo)
        {
            stockInicial = balanceInv.StockInicial;
            stockRestante = balanceInv.EnRack;
        }
        else if (eve != null)
        {
            balanceInv.StockInicial = stockInicial;
            balanceInv.EnRack = stockRestante;
        }
        bool balanceInventarioOk = balanceInv.BalanceCerradoOk;

        float throughputReal = palletsEntregados > 0
            ? (horasOperadas > 0.001f ? (palletsEntregados / horasOperadas) : 0f)
            : (eve != null ? eve.TasaRealFlotaPalHora : 0f);
        int activosPiso = 0;
        RobotAMR[] flota = new RobotAMR[]
        {
            eve != null ? eve.robotAMR_01 : null,
            eve != null ? eve.robotAMR_02 : null,
            eve != null ? eve.robotAMR_03 : null
        };

        var duracionesFlota = new List<float>();
        var unidadesJson = new List<ResumenUnidadJsonDTO>(3);

        float sumaTiempoProd = 0f;
        float sumaTiempoRecarga = 0f;
        float sumaTiempoEspera = 0f;
        float sumaTiempoTotalUnidades = 0f;
        float energiaTotalWh = 0f;
        int recargasTotal = 0;
        float pesoTotalPorUnidadesKg = 0f;

        for (int i = 0; i < flota.Length; i++)
        {
            RobotAMR amr = flota[i];
            if (amr == null) continue;

            if (EsUnidadActivaEnPiso(eve, amr))
            {
                activosPiso++;
            }

            MetricasUnidadAMR m = amr.MetricasTurno ?? new MetricasUnidadAMR();
            float efCierre = eve != null ? eve.ObtenerEficienciaOperativaPorUnidad(amr) : 100f;
            float efProm = m.ObtenerEficienciaPromedioPct(efCierre);

            if (m.DuracionesCiclosSeg != null && m.DuracionesCiclosSeg.Count > 0)
            {
                duracionesFlota.AddRange(m.DuracionesCiclosSeg);
            }

            float tiempoUnidad = m.TiempoProductivoSeg + m.TiempoRecargaSeg + m.TiempoBancaSeg +
                                 m.TiempoInactivoLibreSeg + m.TiempoBloqueoTotalSeg + m.TiempoIndisponibleSeg;
            sumaTiempoProd += m.TiempoProductivoSeg;
            sumaTiempoRecarga += m.TiempoRecargaSeg;
            sumaTiempoEspera += m.TiempoBloqueoTotalSeg;
            sumaTiempoTotalUnidades += tiempoUnidad;
            energiaTotalWh += m.EnergiaConsumidaWh;
            recargasTotal += m.ConteoRecargas;
            pesoTotalPorUnidadesKg += m.PesoMovidoKg;

            unidadesJson.Add(new ResumenUnidadJsonDTO
            {
                id_robot = amr.idRobot ?? $"AMR-0{i + 1}",
                estado_final = amr.estadoActual.ToString(),
                tipo_falla_final = amr.tipoFallaActual.ToString(),
                pallets_entregados = m.PalletsEntregados,
                peso_movido_kg = m.PesoMovidoKg,
                distancia_vacio_m = m.DistanciaVacioM,
                distancia_cargado_m = m.DistanciaCargadoM,
                tiempo_ciclo_prom_seg = m.ObtenerTiempoCicloPromedioSeg(),
                eficiencia_op_prom_pct = efProm,
                soc_inicial_pct = m.SoCInicialPct,
                soc_final_pct = amr.bateriaActual,
                energia_consumida_wh = m.EnergiaConsumidaWh,
                conteo_recargas = m.ConteoRecargas,
                conteo_entradas_bajo_20 = m.ConteoEntradasBajo20,
                tiempo_productivo_seg = m.TiempoProductivoSeg,
                tiempo_recarga_seg = m.TiempoRecargaSeg,
                tiempo_banca_seg = m.TiempoBancaSeg,
                tiempo_bloqueo_mutex_seg = m.TiempoBloqueoMutexSeg,
                tiempo_bloqueo_vda_lidar_seg = m.TiempoBloqueoVdaLidarSeg,
                tiempo_bloqueo_muelle_seg = m.TiempoBloqueoMuelleSeg,
                tiempo_indisponible_seg = m.TiempoIndisponibleSeg
            });
        }

        if (duracionesFlota.Count == 0 && tms != null && tms.HistorialEstibasTurno != null)
        {
            for (int i = 0; i < tms.HistorialEstibasTurno.Count; i++)
            {
                float tc = tms.HistorialEstibasTurno[i].TiempoCicloRealSeg;
                if (tc > 0f) duracionesFlota.Add(tc);
            }
        }

        float tiempoCicloPromSeg = 0f;
        if (duracionesFlota.Count > 0)
        {
            double acc = 0d;
            for (int i = 0; i < duracionesFlota.Count; i++) acc += duracionesFlota[i];
            tiempoCicloPromSeg = (float)(acc / duracionesFlota.Count);
        }
        float tiempoCicloP95Seg = MetricasUnidadAMR.CalcularPercentil95(duracionesFlota);

        int maxOperativos = activosPiso > 0 ? activosPiso : 2;
        int amrsDesplegadosPiso = Mathf.Clamp((eve != null && eve.flotaEscaladaDual) ? 2 : 1, 1, maxOperativos);
        float tasaTeoricaPalH = amrsDesplegadosPiso * RobotManagerEVE.TasaNominalFisica1AMR;
        float etaColaFinal = eve != null ? eve.ETAColaTurnoHoras : 0f;
        float margenSlaFinal = eve != null ? eve.MargenSLATurnoHoras : horasRestantes;
        string estadoSla = eve != null ? eve.PredictibilidadSLATurno.ToString() : "Standby";

        float pesoTotalDespachadoKg = (tms != null && tms.PesoTotalDespachadoTurnoKg > 0f)
            ? tms.PesoTotalDespachadoTurnoKg
            : pesoTotalPorUnidadesKg;
        float pesoPromPalletKg = palletsEntregados > 0 ? (pesoTotalDespachadoKg / palletsEntregados) : 0f;

        float efPromTurno = eve != null ? eve.EficienciaOperativaPromedioTurno : 100f;
        float efCierreTurno = eve != null ? eve.EficienciaOperativaFlotaActiva : 100f;

        float tiempoOpTurnoSeg = eve != null ? eve.TiempoOperativoTurnoSeg : 0f;
        float pctModoDual = tiempoOpTurnoSeg > 0.001f
            ? Mathf.Clamp((eve.TiempoModoDualTurnoSeg / tiempoOpTurnoSeg) * 100f, 0f, 100f)
            : (eve != null && eve.flotaEscaladaDual ? 100f : 0f);
        float pctProdFlota = sumaTiempoTotalUnidades > 0.001f ? Mathf.Clamp((sumaTiempoProd / sumaTiempoTotalUnidades) * 100f, 0f, 100f) : 0f;
        float pctEsperaBloqueo = sumaTiempoTotalUnidades > 0.001f ? Mathf.Clamp((sumaTiempoEspera / sumaTiempoTotalUnidades) * 100f, 0f, 100f) : 0f;
        float pctRecarga = sumaTiempoTotalUnidades > 0.001f ? Mathf.Clamp((sumaTiempoRecarga / sumaTiempoTotalUnidades) * 100f, 0f, 100f) : 0f;

        int camionesDespachados = tms != null ? tms.TotalCamionesDespachadosTurno : 0;
        int convoyesRenovados = tms != null ? tms.TotalConvoyesRenovadosTurno : 0;
        int clausurasMuelleTotal = tms != null ? tms.TotalClausurasMuelleTurno : 0;
        float tiempoMuellesClausuradosSeg = tms != null ? tms.TotalTiempoMuellesClausuradosSeg : 0f;
        int inspeccionesHumanasTotal = tms != null ? tms.TotalInspeccionesHumanasTurno : 0;

        int descargasCriticas = eve != null ? eve.contadorDescargasCriticasTurno : 0;
        int fallasHw = eve != null ? eve.contadorFallasHardwareTurno : 0;

        int dronTotal = dron != null ? dron.TotalIntervencionesTurno : 0;
        int dronDespejes = dron != null ? dron.ConteoDespejesPasilloTurno : 0;
        int dronRescates = dron != null ? dron.ConteoRescatesAMRTurno : 0;
        int dronTraslados = dron != null ? dron.ConteoTrasladosZonaTecnicaTurno : 0;
        float dronVueloSeg = dron != null ? dron.TiempoTotalVueloTurnoSeg : 0f;

        var eventosAExportar = ConstruirListaEventos(dashboard);
        int alertasBuzonTotal = 0;
        for (int i = 0; i < eventosAExportar.Count; i++)
        {
            if (string.Equals(eventosAExportar[i].Fuente, "BUZON_SUPERVISOR", StringComparison.Ordinal))
            {
                alertasBuzonTotal++;
            }
        }

        string[] valoresResumenTurno =
        {
            runId,
            motivoNorm,
            fechaIso,
            nombreEscena,
            horaInicio,
            horaFin,
            FormatearFloat(horasOperadas, inv, "F3"),
            FormatearFloat(horasRestantes, inv, "F3"),
            turnoCerrado ? "TRUE" : "FALSE",
            causaCierre,
            admisionBloqueada ? "TRUE" : "FALSE",
            motivoBloqueoAdmision,
            lotesAdmitidos.ToString(inv),
            lotesRechazados.ToString(inv),
            palletsAdmitidosTotal.ToString(inv),
            palletsRechazadosTotal.ToString(inv),
            palletsEntregados.ToString(inv),
            palletsPendientesCierre.ToString(inv),
            palletsEnPasilloCierre.ToString(inv),
            FormatearFloat(pctCumplimientoCola, inv, "F2"),
            stockInicial.ToString(inv),
            stockRestante.ToString(inv),
            FormatearFloat(throughputReal, inv, "F2"),
            FormatearFloat(tasaTeoricaPalH, inv, "F1"),
            FormatearFloat(etaColaFinal, inv, "F3"),
            FormatearFloat(margenSlaFinal, inv, "F3"),
            estadoSla,
            FormatearFloat(tiempoCicloPromSeg, inv, "F2"),
            FormatearFloat(tiempoCicloP95Seg, inv, "F2"),
            FormatearFloat(pesoTotalDespachadoKg, inv, "F1"),
            FormatearFloat(pesoPromPalletKg, inv, "F1"),
            FormatearFloat(efPromTurno, inv, "F2"),
            FormatearFloat(efCierreTurno, inv, "F2"),
            FormatearFloat(pctModoDual, inv, "F2"),
            FormatearFloat(pctProdFlota, inv, "F2"),
            FormatearFloat(pctEsperaBloqueo, inv, "F2"),
            FormatearFloat(pctRecarga, inv, "F2"),
            FormatearFloat(energiaTotalWh, inv, "F2"),
            recargasTotal.ToString(inv),
            camionesDespachados.ToString(inv),
            convoyesRenovados.ToString(inv),
            clausurasMuelleTotal.ToString(inv),
            FormatearFloat(tiempoMuellesClausuradosSeg, inv, "F2"),
            inspeccionesHumanasTotal.ToString(inv),
            descargasCriticas.ToString(inv),
            fallasHw.ToString(inv),
            dronTotal.ToString(inv),
            dronDespejes.ToString(inv),
            dronRescates.ToString(inv),
            dronTraslados.ToString(inv),
            FormatearFloat(dronVueloSeg, inv, "F2"),
            alertasBuzonTotal.ToString(inv),
            balanceInv.EnRack.ToString(inv),
            balanceInv.Reservado.ToString(inv),
            balanceInv.EnTransito.ToString(inv),
            balanceInv.Entregado.ToString(inv),
            balanceInv.Merma.ToString(inv),
            balanceInventarioOk ? "TRUE" : "FALSE"
        };

        // 1. resumen_turno.csv
        var sbResumen = new StringBuilder(2048);
        sbResumen.AppendLine(ConstruirLineaCSV(ColumnasResumenTurno));
        AgregarFila(sbResumen, ref totalFilasExportadas, valoresResumenTurno);
        File.WriteAllText(rutaResumenTurno, sbResumen.ToString(), Utf8ConBom);

        // 2. flota_unidades.csv
        var sbFlota = new StringBuilder(2048);
        sbFlota.AppendLine("run_id,id_robot,estado_final,tipo_falla_final,en_reserva_banca,retornando_banca,pallets_entregados,peso_movido_kg,distancia_vacio_m,distancia_cargado_m,tiempo_ciclo_prom_seg,tiempo_ciclo_min_seg,tiempo_ciclo_max_seg,tiempo_ciclo_p95_seg,eficiencia_op_prom_pct,eficiencia_op_cierre_pct,soc_inicial_pct,soc_final_pct,energia_consumida_wh,conteo_recargas,conteo_entradas_bajo_20,tiempo_productivo_seg,tiempo_recarga_seg,tiempo_banca_seg,tiempo_inactivo_libre_seg,tiempo_bloqueo_mutex_seg,tiempo_bloqueo_vda_lidar_seg,tiempo_bloqueo_muelle_seg,tiempo_indisponible_seg,pos_x,pos_z");
        for (int i = 0; i < flota.Length; i++)
        {
            RobotAMR amr = flota[i];
            if (amr == null) continue;

            MetricasUnidadAMR m = amr.MetricasTurno ?? new MetricasUnidadAMR();
            float efCierre = eve != null ? eve.ObtenerEficienciaOperativaPorUnidad(amr) : 100f;
            float efProm = m.ObtenerEficienciaPromedioPct(efCierre);

            AgregarFila(
                sbFlota,
                ref totalFilasExportadas,
                runId,
                amr.idRobot ?? $"AMR-0{i + 1}",
                amr.estadoActual.ToString(),
                amr.tipoFallaActual.ToString(),
                (amr.EnReservaBanca || (eve != null && amr == eve.robotAMR_03 && !eve.PuedeOperarAMR03EnPista())) ? "TRUE" : "FALSE",
                amr.RetornandoABanca ? "TRUE" : "FALSE",
                m.PalletsEntregados.ToString(inv),
                FormatearFloat(m.PesoMovidoKg, inv, "F1"),
                FormatearFloat(m.DistanciaVacioM, inv, "F2"),
                FormatearFloat(m.DistanciaCargadoM, inv, "F2"),
                FormatearFloat(m.ObtenerTiempoCicloPromedioSeg(), inv, "F2"),
                FormatearFloat(m.TiempoCicloMinSeg, inv, "F2"),
                FormatearFloat(m.TiempoCicloMaxSeg, inv, "F2"),
                FormatearFloat(m.ObtenerTiempoCicloP95Seg(), inv, "F2"),
                FormatearFloat(efProm, inv, "F2"),
                FormatearFloat(efCierre, inv, "F2"),
                FormatearFloat(m.SoCInicialPct, inv, "F2"),
                FormatearFloat(amr.bateriaActual, inv, "F2"),
                FormatearFloat(m.EnergiaConsumidaWh, inv, "F2"),
                m.ConteoRecargas.ToString(inv),
                m.ConteoEntradasBajo20.ToString(inv),
                FormatearFloat(m.TiempoProductivoSeg, inv, "F2"),
                FormatearFloat(m.TiempoRecargaSeg, inv, "F2"),
                FormatearFloat(m.TiempoBancaSeg, inv, "F2"),
                FormatearFloat(m.TiempoInactivoLibreSeg, inv, "F2"),
                FormatearFloat(m.TiempoBloqueoMutexSeg, inv, "F2"),
                FormatearFloat(m.TiempoBloqueoVdaLidarSeg, inv, "F2"),
                FormatearFloat(m.TiempoBloqueoMuelleSeg, inv, "F2"),
                FormatearFloat(m.TiempoIndisponibleSeg, inv, "F2"),
                FormatearFloat(amr.transform.position.x, inv, "F2"),
                FormatearFloat(amr.transform.position.z, inv, "F2"));
        }
        File.WriteAllText(rutaFlotaUnidades, sbFlota.ToString(), Utf8ConBom);

        // 3. detalle_ciclos_estibas.csv
        var sbDetalle = new StringBuilder(4096);
        sbDetalle.AppendLine("run_id,indice_entrega,timestamp_entrega,hora_despacho_turno,id_lote,id_robot,id_pallet,sku,producto,peso_kg,coordenada_origen,estante_origen,numero_muelle,id_camion_secuencial,slot_lifo,tiempo_ciclo_real_seg,tiempo_ciclo_teorico_seg,tiempo_espera_ciclo_seg,bateria_al_entregar_pct,eficiencia_al_entregar_pct,id_pallet_stock");
        if (tms != null && tms.HistorialEstibasTurno != null)
        {
            IReadOnlyList<ModuloDespachoTMS.RegistroEstibaTurno> estibas = tms.HistorialEstibasTurno;
            for (int i = 0; i < estibas.Count; i++)
            {
                var reg = estibas[i];
                string estante = !string.IsNullOrEmpty(reg.EstanteOrigen)
                    ? reg.EstanteOrigen
                    : ModuloDespachoTMS.ResolverEstanteDesdeCoordenada(reg.CoordenadaOrigen);

                AgregarFila(
                    sbDetalle,
                    ref totalFilasExportadas,
                    runId,
                    (i + 1).ToString(inv),
                    reg.Timestamp ?? string.Empty,
                    reg.HoraDespachoTurno ?? string.Empty,
                    reg.IdLote ?? string.Empty,
                    reg.IdRobot ?? string.Empty,
                    reg.IdPallet ?? string.Empty,
                    reg.SKU ?? string.Empty,
                    reg.Producto ?? string.Empty,
                    FormatearFloat(reg.PesoKg, inv, "F1"),
                    reg.CoordenadaOrigen ?? string.Empty,
                    estante,
                    reg.NumeroCamion.ToString(inv),
                    reg.IdCamionSecuencial.ToString(inv),
                    reg.SlotLIFO.ToString(inv),
                    FormatearFloat(reg.TiempoCicloRealSeg, inv, "F2"),
                    FormatearFloat(reg.TiempoCicloTeoricoSeg, inv, "F2"),
                    FormatearFloat(reg.TiempoEsperaCicloSeg, inv, "F2"),
                    FormatearFloat(reg.BateriaAlEntregarPct, inv, "F2"),
                    FormatearFloat(reg.EficienciaAlEntregarPct, inv, "F2"),
                    reg.IdPalletStock ?? string.Empty);
            }
        }
        File.WriteAllText(rutaDetalleCiclos, sbDetalle.ToString(), Utf8ConBom);

        // 4. eventos_y_buzon.csv
        var sbEventos = new StringBuilder(8192);
        sbEventos.AppendLine("run_id,indice,hora_turno,fuente,categoria,severidad,entidad,mensaje");
        for (int i = 0; i < eventosAExportar.Count; i++)
        {
            var ev = eventosAExportar[i];
            AgregarFila(
                sbEventos,
                ref totalFilasExportadas,
                runId,
                ev.Indice > 0 ? ev.Indice.ToString(inv) : (i + 1).ToString(inv),
                ev.HoraTurno ?? string.Empty,
                ev.Fuente ?? "EVE",
                ev.Categoria ?? "OPERACION",
                ev.Severidad ?? "INFO",
                ev.Entidad ?? "PLANTA",
                ev.Mensaje ?? string.Empty);
        }
        File.WriteAllText(rutaEventosBuzon, sbEventos.ToString(), Utf8ConBom);

        // 5. resumen_corrida.json
        var dtoJson = new ResumenCorridaJsonDTO
        {
            run_id = runId,
            motivo_exportacion = motivoNorm,
            fecha_exportacion_iso = fechaIso,
            escena = nombreEscena,
            hora_inicio_turno = horaInicio,
            hora_fin_turno = horaFin,
            horas_operadas = horasOperadas,
            horas_restantes_cierre = horasRestantes,
            turno_cerrado = turnoCerrado,
            causa_cierre_turno = causaCierre,
            admision_bloqueada = admisionBloqueada,
            motivo_bloqueo_admision = motivoBloqueoAdmision,
            lotes_admitidos = lotesAdmitidos,
            lotes_rechazados = lotesRechazados,
            pallets_admitidos_total = palletsAdmitidosTotal,
            pallets_entregados = palletsEntregados,
            pallets_pendientes_cierre = palletsPendientesCierre,
            pallets_en_pasillo_cierre = palletsEnPasilloCierre,
            pct_cumplimiento_cola = pctCumplimientoCola,
            stock_inicial = stockInicial,
            stock_restante = stockRestante,
            stock_en_rack = balanceInv.EnRack,
            stock_reservado = balanceInv.Reservado,
            stock_en_transito = balanceInv.EnTransito,
            stock_entregado = balanceInv.Entregado,
            stock_merma = balanceInv.Merma,
            balance_inventario_ok = balanceInventarioOk,
            throughput_real_pal_h = throughputReal,
            tasa_teorica_flota_pal_h = tasaTeoricaPalH,
            eta_cola_final_h = float.IsInfinity(etaColaFinal) ? -1f : etaColaFinal,
            margen_sla_final_h = margenSlaFinal,
            estado_predictibilidad_sla = estadoSla,
            tiempo_ciclo_prom_seg = tiempoCicloPromSeg,
            tiempo_ciclo_p95_seg = tiempoCicloP95Seg,
            peso_total_despachado_kg = pesoTotalDespachadoKg,
            peso_prom_pallet_kg = pesoPromPalletKg,
            eficiencia_op_prom_turno_pct = efPromTurno,
            eficiencia_op_cierre_pct = efCierreTurno,
            pct_tiempo_modo_dual = pctModoDual,
            pct_tiempo_productivo_flota = pctProdFlota,
            pct_tiempo_espera_bloqueo = pctEsperaBloqueo,
            pct_tiempo_recarga = pctRecarga,
            energia_consumida_total_wh = energiaTotalWh,
            recargas_inductivas_total = recargasTotal,
            camiones_despachados_total = camionesDespachados,
            convoyes_renovados = convoyesRenovados,
            clausuras_muelle_total = clausurasMuelleTotal,
            tiempo_muelles_clausurados_seg = tiempoMuellesClausuradosSeg,
            inspecciones_humanas_total = inspeccionesHumanasTotal,
            descargas_criticas_3pct = descargasCriticas,
            fallas_hw_irrecuperables = fallasHw,
            intervenciones_dron_total = dronTotal,
            dron_despejes_pasillo = dronDespejes,
            dron_rescates_amr = dronRescates,
            dron_traslados_zona_tecnica = dronTraslados,
            dron_tiempo_vuelo_seg = dronVueloSeg,
            alertas_buzon_total = alertasBuzonTotal,
            unidades = unidadesJson,
            muelles = ConstruirMuellesJson(tms),
            lotes = eve != null && eve.HistorialLotesTurno != null
                ? new List<RegistroLoteTurno>(eve.HistorialLotesTurno)
                : new List<RegistroLoteTurno>()
        };
        File.WriteAllText(rutaResumenJson, JsonUtility.ToJson(dtoJson, true), Utf8ConBom);

        // 6. historico_turnos.csv acumulativo (1 fila plana por corrida, protegiendo cambios de esquema)
        if (registrarEnHistorico)
        {
            string cabeceraEsperada = ConstruirLineaCSV(ColumnasResumenTurno);
            bool archivoExiste = File.Exists(rutaHistoricoTurnos) && new FileInfo(rutaHistoricoTurnos).Length > 0;
            if (archivoExiste)
            {
                string primeraLinea = string.Empty;
                using (var sr = new StreamReader(rutaHistoricoTurnos, Utf8ConBom, detectEncodingFromByteOrderMarks: true))
                {
                    primeraLinea = sr.ReadLine() ?? string.Empty;
                }
                if (!string.Equals(primeraLinea.TrimStart('\uFEFF'), cabeceraEsperada, StringComparison.Ordinal))
                {
                    string backupRuta = Path.Combine(
                        carpetaBase,
                        $"historico_turnos_legacy_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
                    File.Move(rutaHistoricoTurnos, backupRuta);
                    Debug.LogWarning($"[ExportadorProductividad]: Cambio de esquema detectado en historico_turnos.csv; histórico previo respaldado en '{backupRuta}'.");
                    archivoExiste = false;
                }
            }
            if (!archivoExiste)
            {
                File.WriteAllText(rutaHistoricoTurnos, cabeceraEsperada + Environment.NewLine, Utf8ConBom);
            }
            File.AppendAllText(rutaHistoricoTurnos, ConstruirLineaCSV(valoresResumenTurno) + Environment.NewLine, Utf8SinBom);
            totalFilasExportadas++;
        }

        // Notificar terminal y Buzón DESPUÉS de materializar todos los archivos
        if (notificarUI && dashboard != null)
        {
            dashboard.RegistrarLog($"<color=#10B981><b>[INFORME PRODUCTIVIDAD]:</b></color> Paquete generado ({totalFilasExportadas} filas, {runId}) en: {carpetaCorrida}");
            dashboard.RegistrarFeedbackSupervisor($"[INFORME PRODUCTIVIDAD — {horaFin}]: Corrida {runId} ({motivoNorm}) exportada con {palletsEntregados} estibas y {totalFilasExportadas} filas en '{carpetaCorrida}'.");

            if (!string.Equals(motivoNorm, "CIERRE_AUTOMATICO", StringComparison.OrdinalIgnoreCase))
            {
                dashboard.MostrarPopUpEjecutivoSLA(
                    "<color=#10B981>INFORME EXPORTADO (CSV/JSON)</color>",
                    $"Corrida: {runId} ({totalFilasExportadas} filas)\nCarpeta: {carpetaCorrida}",
                    4.0f);
            }
        }

        return new ResultadoExportacionProductividad
        {
            RunId = runId,
            CarpetaCorrida = carpetaCorrida,
            RutaResumenTurnoCSV = rutaResumenTurno,
            RutaFlotaUnidadesCSV = rutaFlotaUnidades,
            RutaDetalleCiclosCSV = rutaDetalleCiclos,
            RutaEventosBuzonCSV = rutaEventosBuzon,
            RutaResumenJSON = rutaResumenJson,
            RutaHistoricoTurnosCSV = registrarEnHistorico ? rutaHistoricoTurnos : string.Empty,
            TotalFilasExportadas = totalFilasExportadas,
            PalletsEntregados = palletsEntregados,
            TotalEventos = eventosAExportar.Count
        };
    }

    private static List<RegistroEventoProductividad> ConstruirListaEventos(DashboardUI dashboard)
    {
        var lista = new List<RegistroEventoProductividad>();
        if (dashboard == null) return lista;

        if (dashboard.HistorialEventosTurnoCompleto != null && dashboard.HistorialEventosTurnoCompleto.Count > 0)
        {
            for (int i = 0; i < dashboard.HistorialEventosTurnoCompleto.Count; i++)
            {
                lista.Add(dashboard.HistorialEventosTurnoCompleto[i]);
            }
            return lista;
        }

        IReadOnlyList<string> respaldo = dashboard.ObtenerLineasBitacoraLimpia();
        if (respaldo != null)
        {
            for (int i = 0; i < respaldo.Count; i++)
            {
                string msg = respaldo[i];
                ClasificadorEventosProductividad.ClasificarEventoSCADA(
                    msg,
                    "EVE",
                    out string fuente,
                    out string categoria,
                    out string severidad,
                    out string entidad);
                lista.Add(new RegistroEventoProductividad
                {
                    Indice = i + 1,
                    HoraTurno = RelojSimuladorTurno.HoraActualFormateada,
                    Fuente = fuente,
                    Categoria = categoria,
                    Severidad = severidad,
                    Entidad = entidad,
                    Mensaje = msg
                });
            }
        }
        return lista;
    }

    private static List<ResumenMuelleJsonDTO> ConstruirMuellesJson(ModuloDespachoTMS tms)
    {
        var lista = new List<ResumenMuelleJsonDTO>(3);
        if (tms == null) return lista;

        for (int c = 1; c <= 3; c++)
        {
            lista.Add(new ResumenMuelleJsonDTO
            {
                numero_muelle = c,
                muelle_activo = tms.CamionTurnoActual == c,
                id_camion_secuencial = tms.ObtenerIdCamionSecuencialActual(c),
                estibas_actuales = tms.ObtenerCantidadEstibasCamion(c),
                peso_actual_kg = tms.ObtenerPesoCamion(c),
                sellado = tms.EstaCamionSellado(c),
                inspeccion_humana = tms.EstaEnInspeccionHumana(c),
                clausurado_por_incidente = tms.EstaMuelleClausuradoPorIncidente(c),
                motivo_clausura = tms.ObtenerMotivoClausuraMuelle(c),
                tiempo_clausurado_seg = tms.ObtenerTiempoClausuraMuelleSeg(c),
                tiempo_inspeccion_seg = tms.ObtenerTiempoInspeccionMuelleSeg(c)
            });
        }
        return lista;
    }

    private static string SanitizarNombreCarpeta(string nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre)) return "RUN_SIN_ID";
        char[] invalidos = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(nombre.Length);
        for (int i = 0; i < nombre.Length; i++)
        {
            char ch = nombre[i];
            sb.Append(Array.IndexOf(invalidos, ch) >= 0 ? '_' : ch);
        }
        return sb.ToString();
    }

    private static string FormatearFloat(float valor, CultureInfo inv, string formato = "F2")
    {
        if (float.IsNaN(valor)) return "0";
        if (float.IsPositiveInfinity(valor)) return "INF";
        if (float.IsNegativeInfinity(valor)) return "-INF";
        return valor.ToString(formato, inv);
    }

    private static string ConstruirLineaCSV(string[] columnas)
    {
        var sb = new StringBuilder(columnas.Length * 16);
        for (int i = 0; i < columnas.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(EscaparCSV(columnas[i]));
        }
        return sb.ToString();
    }

    private static void AgregarFila(StringBuilder sb, ref int contadorFilas, params string[] columnas)
    {
        for (int i = 0; i < columnas.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(EscaparCSV(columnas[i]));
        }
        sb.AppendLine();
        contadorFilas++;
    }

    private static string EscaparCSV(string campo)
    {
        if (string.IsNullOrEmpty(campo)) return string.Empty;
        string limpio = campo.Replace('\r', ' ').Replace('\n', ' ');
        bool requiereComillas = limpio.IndexOfAny(new[] { ',', '"', ';' }) >= 0 ||
                                limpio.StartsWith(" ") ||
                                limpio.EndsWith(" ");
        if (!requiereComillas) return limpio;
        return "\"" + limpio.Replace("\"", "\"\"") + "\"";
    }
}
