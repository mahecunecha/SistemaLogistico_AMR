using UnityEngine;

/// <summary>
/// Núcleo único y puro de tiempos de ciclo, límites de velocidad en rampa (potencia nominal 2.6 kW),
/// autonomía operativa y proyección de horizonte O(1) sobre el pack real de 6,000 Wh y tasas 16.2 / 32.4 pal/h.
/// Sin dependencias de escena.
/// </summary>
public static class ModeloCicloETA
{
    public const float TasaNominalFisica1AMR = 16.2f;
    public const float TasaNominalPalletHora1AMR = TasaNominalFisica1AMR;
    public const float TasaNominalFisica2AMRs = TasaNominalFisica1AMR * 2.0f;
    public const float TiempoCicloFisicoNominalSeg = 3600.0f / TasaNominalFisica1AMR; // 222.22 s

    public const float DistanciaCicloReferenciaTramoM = 85.5f;
    public const float TiempoManiobraReferenciaSeg = ModeloEnergiaKMP1500.DuracionElevacionCicloReferenciaSeg; // 6.10 s
    public const float VentanaAutonomaBuffer1AMRHoras = 2.0f;
    public const float VentanaAutonomaBuffer2AMRsHoras = 3.5f;

    public static float CalcularVelocidadTransporteParaPeso(
        float pesoKg,
        float velocidadBase = ModeloEnergiaKMP1500.VelocidadMaximaNominalKMF,
        float coeficientePeso = ModeloEnergiaKMP1500.CoeficientePesoNominal)
    {
        float pesoAplicado = pesoKg > 0f ? pesoKg : Pedido.PesoReferenciaBaseKg;
        return Mathf.Max(0.35f, velocidadBase - (pesoAplicado * coeficientePeso));
    }

    /// <summary>
    /// Límite físico de velocidad de ascenso en rampa derivado de la potencia nominal de tracción (2.6 kW),
    /// eficiencia mecánica (0.68), pendiente nominal (1.61264 / 13.65) y resistencia a la rodadura.
    /// </summary>
    public static float CalcularVelocidadLimitePotenciaRampa(float pesoKg, bool conCarga)
    {
        float masaCarga = conCarga ? Mathf.Max(0f, pesoKg > 0f ? pesoKg : Pedido.PesoReferenciaBaseKg) : 0f;
        float masaTotalKg = ModeloEnergiaKMP1500.MasaChasisKMFKg + masaCarga;
        float sinTheta = ModeloEnergiaKMP1500.DesnivelRampaCamionM / ModeloEnergiaKMP1500.LongitudRampaCamionM;
        float fuerzaTotalN = masaTotalKg * ModeloEnergiaKMP1500.GravedadMs2 * (sinTheta + ModeloEnergiaKMP1500.CoeficienteRodaduraRampa);
        float potenciaEfectivaW = ModeloEnergiaKMP1500.PotenciaTraccionNominalKw * 1000.0f * ModeloEnergiaKMP1500.EficienciaTraccionAscenso;
        return fuerzaTotalN > 0.001f
            ? (potenciaEfectivaW / fuerzaTotalN)
            : ModeloEnergiaKMP1500.VelocidadMaximaNominalKMF;
    }

    public static float CalcularFactorVelocidadRampa(bool enRampa, bool subiendo, bool conCarga, float pesoKg)
    {
        if (!enRampa) return 1.0f;

        if (subiendo)
        {
            if (!conCarga)
            {
                float vLimVacio = CalcularVelocidadLimitePotenciaRampa(0f, false);
                float ratioLimVacio = vLimVacio / ModeloEnergiaKMP1500.VelocidadMaximaNominalKMF;
                return Mathf.Min(0.85f, ratioLimVacio);
            }

            float pesoClamped = Mathf.Clamp(
                pesoKg > 0f ? pesoKg : Pedido.PesoReferenciaBaseKg,
                Pedido.PesoMinimoIndustrialKg,
                Pedido.PesoMaximoIndustrialKg);
            float t = Mathf.InverseLerp(Pedido.PesoMinimoIndustrialKg, Pedido.PesoMaximoIndustrialKg, pesoClamped);
            float factorCalibrado = Mathf.Lerp(0.78f, 0.62f, t);

            float vPlana = CalcularVelocidadTransporteParaPeso(pesoClamped);
            float vLimCarga = CalcularVelocidadLimitePotenciaRampa(pesoClamped, true);
            float ratioLimCarga = vPlana > 0.001f ? (vLimCarga / vPlana) : 1.0f;
            return Mathf.Min(factorCalibrado, ratioLimCarga);
        }

        return conCarga ? 0.60f : ModeloEnergiaKMP1500.FactorVelocidadDescensoRampa;
    }

    /// <summary>
    /// Tiempo de ciclo de referencia (s) incluyendo rampa real (13.65 m subida/bajada) y límite de potencia 2.6 kW.
    /// Converge a ~220.1 s a 1,000 kg (tasa física ~16.2–16.36 pal/h) y penaliza cargas pesadas hasta 1,250 kg.
    /// </summary>
    public static float CalcularTiempoCicloReferenciaSeg(float pesoKg)
    {
        float pesoAplicado = pesoKg > 0f ? pesoKg : Pedido.PesoReferenciaBaseKg;
        float vIda = ModeloEnergiaKMP1500.VelocidadMaximaNominalKMF;
        float vCarga = CalcularVelocidadTransporteParaPeso(pesoAplicado);

        float largoRampa = Mathf.Min(ModeloEnergiaKMP1500.LongitudRampaCamionM, DistanciaCicloReferenciaTramoM);
        float tramoPlano = Mathf.Max(0f, DistanciaCicloReferenciaTramoM - largoRampa);

        float fVelBajada = CalcularFactorVelocidadRampa(true, false, false, 0f);
        float fVelSubida = CalcularFactorVelocidadRampa(true, true, true, pesoAplicado);
        float vBajada = Mathf.Max(0.10f, vIda * fVelBajada);
        float vSubida = Mathf.Max(0.10f, Mathf.Min(vCarga * fVelSubida, CalcularVelocidadLimitePotenciaRampa(pesoAplicado, true)));

        float tIda = (tramoPlano / vIda) + (largoRampa / vBajada);
        float tVuelta = (tramoPlano / vCarga) + (largoRampa / vSubida);
        return tIda + tVuelta + TiempoManiobraReferenciaSeg;
    }

    public static float CalcularFactorMasaCiclo(float pesoKg, bool modoDegradacion = false)
    {
        float pesoAplicado = pesoKg > 0f ? pesoKg : Pedido.PesoReferenciaBaseKg;
        float cicloBase = CalcularTiempoCicloReferenciaSeg(Pedido.PesoReferenciaBaseKg);
        float cicloActual = CalcularTiempoCicloReferenciaSeg(pesoAplicado);
        float factor = cicloActual > 0f ? Mathf.Min(1.0f, cicloBase / cicloActual) : 1.0f;

        if (pesoAplicado > Pedido.PesoReferenciaBaseKg)
        {
            float factorRampaBase = CalcularFactorVelocidadRampa(true, true, true, Pedido.PesoReferenciaBaseKg);
            float factorRampaActual = CalcularFactorVelocidadRampa(true, true, true, pesoAplicado);
            float ratioRampa = factorRampaBase > 0f ? Mathf.Min(1.0f, factorRampaActual / factorRampaBase) : 1.0f;
            factor *= Mathf.Lerp(1.0f, ratioRampa, 0.70f);
        }

        if (modoDegradacion)
        {
            factor *= 0.50f;
        }
        return Mathf.Clamp01(factor);
    }

    public static float CalcularFactorHolguraTemporalSLA(int palletsCola, float horasRestantes, int amrsActivos = 1)
    {
        if (palletsCola <= 0) return 1.0f;
        int n = Mathf.Clamp(amrsActivos, 1, 2);
        float ventanaMax = (n == 1) ? VentanaAutonomaBuffer1AMRHoras : VentanaAutonomaBuffer2AMRsHoras;
        float horasEfectivas = Mathf.Min(Mathf.Max(0f, horasRestantes), ventanaMax);
        float capacidadNominal = TasaNominalPalletHora1AMR * n * horasEfectivas;
        return capacidadNominal <= 0f ? 0f : Mathf.Min(1.0f, capacidadNominal / palletsCola);
    }

    /// <summary>
    /// Autonomía operativa en horas sobre la ventana útil LiFePO4 (80% -> 20% = 60% SoC) usando ModeloEnergiaKMP1500
    /// sin doble conteo en rampa.
    /// </summary>
    public static float EstimarAutonomiaVentanaUtilHoras(
        float pesoKg,
        float distanciaTramoM = 95.0f,
        float coefVacio = ModeloEnergiaKMP1500.CoeficienteVacioDefault,
        float coefCarga = ModeloEnergiaKMP1500.CoeficienteCargaDefault,
        float consumoIdlePctSeg = ModeloEnergiaKMP1500.ConsumoIdleDefault)
    {
        float peso = Mathf.Clamp(
            pesoKg > 0f ? pesoKg : Pedido.PesoReferenciaBaseKg,
            Pedido.PesoMinimoIndustrialKg,
            Pedido.PesoMaximoIndustrialKg);
        float vVacio = ModeloEnergiaKMP1500.VelocidadMaximaNominalKMF;
        float vCarga = CalcularVelocidadTransporteParaPeso(peso);
        float largoRampa = Mathf.Min(ModeloEnergiaKMP1500.LongitudRampaCamionM, Mathf.Max(0f, distanciaTramoM));
        float tramoPlano = Mathf.Max(0f, distanciaTramoM - largoRampa);

        float fVelSubida = CalcularFactorVelocidadRampa(true, true, true, peso);
        float fVelBajada = CalcularFactorVelocidadRampa(true, false, false, 0f);

        float tIda = (tramoPlano / vVacio) + (largoRampa / Mathf.Max(0.10f, vVacio * fVelBajada));
        float tVuelta = (tramoPlano / vCarga) + (largoRampa / Mathf.Max(0.10f, vCarga * fVelSubida));
        const float tEspera = 10.0f;
        float tCiclo = tIda + tVuelta + ModeloEnergiaKMP1500.DuracionElevacionCicloReferenciaSeg + tEspera;

        float eTotalCiclo = ModeloEnergiaKMP1500.EstimarConsumoCicloReferenciaPct(
            peso,
            distanciaTramoM,
            coefVacio,
            coefCarga,
            consumoIdlePctSeg,
            tEspera);
        if (eTotalCiclo <= 0f || tCiclo <= 0f) return 0f;
        float tasaPctHora = eTotalCiclo * (3600.0f / tCiclo);
        return ModeloEnergiaKMP1500.VentanaRecargaNominalPct / tasaPctHora;
    }

    /// <summary>
    /// Proyección de horizonte O(1) unificada sobre el pack real de 6,000 Wh, tasas físicas 16.2 / 32.4 pal/h,
    /// masa real/base 1,000 kg y tiempo restante exacto del RelojSimuladorTurno (sin piso artificial de 0.5 h).
    /// </summary>
    public static RobotManagerEVE.ResultadoHorizonteO1 CalcularProyeccionHorizonte(
        int nuevosPedidos,
        float bateriaAMR01,
        float bateriaAMR02,
        float horaTurnoActual,
        int amrsActivosFlota = 2,
        float pesoPromedioPalletKg = Pedido.PesoReferenciaBaseKg)
    {
        int pedidos = Mathf.Max(0, nuevosPedidos);
        float pesoAplicado = pesoPromedioPalletKg > 0f ? pesoPromedioPalletKg : Pedido.PesoReferenciaBaseKg;
        float energiaPorPedidoPct = ModeloEnergiaKMP1500.EstimarConsumoCicloReferenciaPct(
            pesoAplicado,
            DistanciaCicloReferenciaTramoM);

        float energiaRequerida = pedidos * energiaPorPedidoPct;
        float energiaDisponible = Mathf.Max(0f, bateriaAMR01 - ModeloEnergiaKMP1500.UmbralSeguridadLiFePO4) +
                                  Mathf.Max(0f, bateriaAMR02 - ModeloEnergiaKMP1500.UmbralSeguridadLiFePO4);
        float deficitSoC = Mathf.Max(0f, energiaRequerida - energiaDisponible);
        float pesoLoteKg = pedidos * pesoAplicado;

        float horasRestantes = RelojSimuladorTurno.CalcularHorasRestantesDesde(horaTurnoActual);
        int amrsVivos = Mathf.Clamp(amrsActivosFlota, 0, 3);
        float tasaAbsorcionFlotaActual = amrsVivos * TasaNominalFisica1AMR;

        int pedidosAbsorbibles = Mathf.Clamp(Mathf.FloorToInt(horasRestantes * tasaAbsorcionFlotaActual), 0, pedidos);
        int pedidosRezagados = Mathf.Max(0, pedidos - pedidosAbsorbibles);
        float porcentajeCarryOver = pedidos > 0 ? (pedidosRezagados / (float)pedidos) * 100f : 0f;

        int amrPorTiempo = pedidos > 0
            ? (horasRestantes > 0.0001f ? Mathf.CeilToInt(pedidos / (horasRestantes * TasaNominalFisica1AMR)) : pedidos)
            : 0;
        int amrPorEnergia = pedidos > 0
            ? Mathf.CeilToInt(energiaRequerida / ModeloEnergiaKMP1500.VentanaRecargaNominalPct)
            : 0;
        int amrRequeridos = pedidos > 0 ? Mathf.Max(1, Mathf.Max(amrPorTiempo, amrPorEnergia)) : 0;

        RobotManagerEVE.EscenarioHorizonte escenario;
        string etiquetaEscenario;
        if (horaTurnoActual <= 3.0f)
        {
            escenario = RobotManagerEVE.EscenarioHorizonte.EscenarioA_InicioTurno;
            etiquetaEscenario = "ESCENARIO A (INICIO TURNO)";
        }
        else if (horaTurnoActual <= 6.0f)
        {
            escenario = RobotManagerEVE.EscenarioHorizonte.EscenarioB_Madrugada;
            etiquetaEscenario = "ESCENARIO B (MADRUGADA)";
        }
        else
        {
            escenario = RobotManagerEVE.EscenarioHorizonte.EscenarioC_FinalTurno;
            etiquetaEscenario = "ESCENARIO C (FINAL TURNO)";
        }

        return new RobotManagerEVE.ResultadoHorizonteO1
        {
            Escenario = escenario,
            HoraTurnoActual = horaTurnoActual,
            HorasRestantes = horasRestantes,
            NuevosPedidos = pedidos,
            EnergiaRequeridaSoC = energiaRequerida,
            EnergiaDisponibleSoC = energiaDisponible,
            DeficitSoC = deficitSoC,
            PesoLoteKg = pesoLoteKg,
            PedidosAbsorbibles = pedidosAbsorbibles,
            PedidosRezagados = pedidosRezagados,
            PorcentajeCarryOver = porcentajeCarryOver,
            AMRRequeridos = amrRequeridos,
            EtiquetaEscenario = etiquetaEscenario
        };
    }
}
