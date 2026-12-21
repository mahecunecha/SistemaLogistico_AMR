using UnityEngine;

/// <summary>
/// Núcleo único y puro de termodinámica y consumo energético del KUKA KMP 1500P-CB (6,000 Wh | LiFePO4).
/// Sin dependencias de escena. Elimina el doble conteo en rampas separando rodadura base (1.0x plano/ascenso,
/// 0.80x descenso) del trabajo gravitacional real (m * g * dy / eta_ascenso).
/// </summary>
public static class ModeloEnergiaKMP1500
{
    public const float CapacidadPackWh = 6000.0f;
    public const float WhPorPorcentajeSoC = CapacidadPackWh / 100.0f; // 60.0 Wh por 1% SoC
    public const float PotenciaMediaOperativaKw = 0.75f;
    public const float PotenciaTraccionNominalKw = 2.6f;
    public const float PotenciaElevacionNominalKw = 3.0f;

    public const float MasaChasisKMFKg = 450.0f;
    public const float EficienciaTraccionAscenso = 0.68f;
    public const float GravedadMs2 = 9.81f;
    public const float CoeficienteRodaduraRampa = 0.025f;

    public const float VelocidadMaximaNominalKMF = 1.25f;
    public const float CoeficientePesoNominal = 0.0006f;

    public const float DesnivelRampaCamionM = 1.61264f;
    public const float LongitudRampaCamionM = 13.65f;
    public const float DuracionElevacionCicloReferenciaSeg = 6.10f;
    public const float DuracionElevacionEntregaSeg = 1.95f;

    public const float DuracionRecargaRealSegundos = 7200.0f; // 2 horas reales (20% -> 80%)
    public const float VentanaRecargaNominalPct = 60.0f;

    public const float UmbralSeguridadLiFePO4 = 20.0f;
    public const float UmbralAlertaCritica6 = 6.0f;
    public const float UmbralApagadoInminente3 = 3.0f;
    public const float ReservaSeguridadEscalon6 = 0.50f;

    public const float CoeficienteVacioDefault = 0.00050f;
    public const float CoeficienteCargaDefault = 0.000145f;
    public const float ConsumoIdleDefault = 0.00024f;

    public const float FactorRodaduraDescensoRampa = 0.80f;
    public const float FactorVelocidadDescensoRampa = 0.65f;
    public const float RuidoTermicoMin = 0.98f;
    public const float RuidoTermicoMax = 1.15f;
    public const float RuidoTermicoPromedio = 1.065f;

    public static float ConvertirWhAPorcentajeSoC(float energiaWh)
    {
        if (energiaWh <= 0f) return 0f;
        return (energiaWh / CapacidadPackWh) * 100.0f;
    }

    public static float ConvertirPorcentajeSoCAWh(float deltaSoCPct)
    {
        if (deltaSoCPct <= 0f) return 0f;
        return deltaSoCPct * WhPorPorcentajeSoC;
    }

    /// <summary>
    /// Factor de rodadura pura en rampa sin doble conteo gravitacional:
    /// plano = 1.0x, ascenso = 1.0x (la gravedad se añade una sola vez vía energía potencial), descenso = 0.80x.
    /// </summary>
    public static float CalcularFactorRodaduraRampa(bool enRampa, bool subiendo)
    {
        if (!enRampa) return 1.0f;
        return subiendo ? 1.0f : FactorRodaduraDescensoRampa;
    }

    public static float CalcularConsumoTramoWh(
        float distanciaMetros,
        float pesoKg,
        float coefVacio,
        float coefCarga,
        bool cargado,
        float factorRuidoTermico = RuidoTermicoMax)
    {
        if (distanciaMetros <= 0f) return 0f;
        if (!cargado)
        {
            return (distanciaMetros * coefVacio) * WhPorPorcentajeSoC;
        }

        float pesoEfectivo = pesoKg > 0f ? pesoKg : Pedido.PesoReferenciaBaseKg;
        float factorCargaRelativa = pesoEfectivo / Pedido.PesoReferenciaBaseKg;
        float tasaPorMetro = coefVacio + (coefCarga * (pesoEfectivo / 100.0f) * factorCargaRelativa);
        float pct = distanciaMetros * tasaPorMetro * factorRuidoTermico;
        return pct * WhPorPorcentajeSoC;
    }

    public static float CalcularConsumoTramo(
        float distanciaMetros,
        float pesoKg,
        float coefVacio,
        float coefCarga,
        bool cargado,
        float factorRuidoTermico = RuidoTermicoMax)
    {
        return ConvertirWhAPorcentajeSoC(
            CalcularConsumoTramoWh(distanciaMetros, pesoKg, coefVacio, coefCarga, cargado, factorRuidoTermico));
    }

    public static float CalcularConsumoAscensoGravitacionalWh(float deltaAlturaMetros, float pesoCargaKg = 0f)
    {
        if (deltaAlturaMetros <= 0f) return 0f;
        float masaTotalKg = MasaChasisKMFKg + Mathf.Max(0f, pesoCargaKg);
        float energiaJoules = (masaTotalKg * GravedadMs2 * deltaAlturaMetros) / EficienciaTraccionAscenso;
        return energiaJoules / 3600.0f;
    }

    public static float CalcularConsumoAscensoGravitacionalPct(float deltaAlturaMetros, float pesoCargaKg = 0f)
    {
        return ConvertirWhAPorcentajeSoC(CalcularConsumoAscensoGravitacionalWh(deltaAlturaMetros, pesoCargaKg));
    }

    /// <summary>
    /// Consumo total (% SoC) de un desplazamiento: rodadura base * factor de rampa + trabajo gravitacional real en ascenso.
    /// </summary>
    public static float CalcularConsumoDesplazamientoPct(
        float distanciaMetros,
        float deltaAlturaMetros,
        float pesoKg,
        float coefVacio,
        float coefCarga,
        bool cargado,
        bool enRampa,
        bool subiendo,
        float factorRuidoTermico = 1.0f)
    {
        float rodadura = CalcularConsumoTramo(distanciaMetros, pesoKg, coefVacio, coefCarga, cargado, factorRuidoTermico)
                       * CalcularFactorRodaduraRampa(enRampa, subiendo);
        float gravitacional = (enRampa && subiendo && deltaAlturaMetros > 0f)
            ? CalcularConsumoAscensoGravitacionalPct(deltaAlturaMetros, cargado ? pesoKg : 0f)
            : 0f;
        return rodadura + gravitacional;
    }

    public static float CalcularConsumoElevacionWh(float duracionSegundos, float pesoKg = Pedido.PesoReferenciaBaseKg)
    {
        if (duracionSegundos <= 0f) return 0f;
        float pesoClamped = Mathf.Clamp(
            pesoKg > 0f ? pesoKg : Pedido.PesoReferenciaBaseKg,
            Pedido.PesoMinimoIndustrialKg,
            Pedido.PesoMaximoIndustrialKg);
        float factorCarga = 1.0f + ((pesoClamped - Pedido.PesoReferenciaBaseKg) * 0.0005f);
        float potenciaW = (PotenciaElevacionNominalKw * 1000.0f) * factorCarga;
        return (potenciaW * duracionSegundos) / 3600.0f;
    }

    public static float CalcularConsumoElevacionPct(float duracionSegundos, float pesoKg = Pedido.PesoReferenciaBaseKg)
    {
        return ConvertirWhAPorcentajeSoC(CalcularConsumoElevacionWh(duracionSegundos, pesoKg));
    }

    /// <summary>
    /// Ruido térmico Perlin determinista y desacoplado por unidad sobre el reloj oficial del turno.
    /// </summary>
    public static float CalcularFactorRuidoTermico(int indiceUnidad, double segundosTurno)
    {
        float semilla = indiceUnidad * 17.31f;
        float x = (float)(segundosTurno * 0.5) + semilla;
        float y = 0.37f + (indiceUnidad * 3.13f);
        return Mathf.Lerp(RuidoTermicoMin, RuidoTermicoMax, Mathf.PerlinNoise(x, y));
    }

    /// <summary>
    /// Estima el tiempo restante en segundos reales para llevar el pack LiFePO4 desde socActual hasta socObjetivo.
    /// </summary>
    public static float EstimarTiempoRecargaRestanteSeg(
        float socActual,
        float socObjetivo = 80.0f,
        float duracionVentana60Seg = DuracionRecargaRealSegundos)
    {
        float delta = Mathf.Max(0f, socObjetivo - socActual);
        float duracion = duracionVentana60Seg > 0f ? duracionVentana60Seg : DuracionRecargaRealSegundos;
        float tasa = VentanaRecargaNominalPct / duracion;
        return tasa > 0f ? (delta / tasa) : 0f;
    }

    /// <summary>
    /// Consumo energético completo (% SoC) de un ciclo de referencia (ida vacío con bajada 0.80x, vuelta cargado
    /// con rodadura 1.0x + trabajo gravitacional real en ascenso, elevación 6.10 s y consumoIdle).
    /// </summary>
    public static float EstimarConsumoCicloReferenciaPct(
        float pesoKg,
        float distanciaTramoM = ModeloCicloETA.DistanciaCicloReferenciaTramoM,
        float coefVacio = CoeficienteVacioDefault,
        float coefCarga = CoeficienteCargaDefault,
        float consumoIdlePctSeg = ConsumoIdleDefault,
        float tiempoEsperaSeg = 10.0f)
    {
        float peso = Mathf.Clamp(
            pesoKg > 0f ? pesoKg : Pedido.PesoReferenciaBaseKg,
            Pedido.PesoMinimoIndustrialKg,
            Pedido.PesoMaximoIndustrialKg);
        float largoRampa = Mathf.Min(LongitudRampaCamionM, Mathf.Max(0f, distanciaTramoM));
        float tramoPlano = Mathf.Max(0f, distanciaTramoM - largoRampa);

        float vVacio = VelocidadMaximaNominalKMF;
        float vCarga = ModeloCicloETA.CalcularVelocidadTransporteParaPeso(peso, vVacio, CoeficientePesoNominal);
        float fVelSubida = ModeloCicloETA.CalcularFactorVelocidadRampa(true, true, true, peso);
        float fVelBajada = ModeloCicloETA.CalcularFactorVelocidadRampa(true, false, false, 0f);

        float tIda = (tramoPlano / vVacio) + (largoRampa / Mathf.Max(0.10f, vVacio * fVelBajada));
        float tVuelta = (tramoPlano / vCarga) + (largoRampa / Mathf.Max(0.10f, vCarga * fVelSubida));
        float tEspera = Mathf.Max(0f, tiempoEsperaSeg);

        float eIda = CalcularConsumoDesplazamientoPct(tramoPlano, 0f, 0f, coefVacio, coefCarga, false, false, false, 1.0f)
                   + CalcularConsumoDesplazamientoPct(largoRampa, 0f, 0f, coefVacio, coefCarga, false, true, false, 1.0f);
        float eVuelta = CalcularConsumoDesplazamientoPct(tramoPlano, 0f, peso, coefVacio, coefCarga, true, false, false, RuidoTermicoPromedio)
                      + CalcularConsumoDesplazamientoPct(largoRampa, DesnivelRampaCamionM, peso, coefVacio, coefCarga, true, true, true, RuidoTermicoPromedio);
        float eElev = CalcularConsumoElevacionPct(DuracionElevacionCicloReferenciaSeg, peso);
        float eIdle = (tIda + tVuelta + DuracionElevacionCicloReferenciaSeg) * consumoIdlePctSeg
                    + tEspera * (consumoIdlePctSeg * 0.5f);

        return eIda + eVuelta + eElev + eIdle;
    }

    public static bool EvaluarViabilidadLiFePO4(
        float bateriaActual,
        float distanciaIda,
        float distanciaVuelta,
        float pesoKg,
        float coefVacio,
        float coefCarga,
        out float bateriaRestanteEstimada,
        float consumoIdlePctSeg = ConsumoIdleDefault,
        float desnivelRestanteM = -1f,
        float velocidadBase = VelocidadMaximaNominalKMF)
    {
        float desnivel = desnivelRestanteM >= 0f
            ? desnivelRestanteM
            : (distanciaVuelta > 0f ? DesnivelRampaCamionM : 0f);
        float factorVelSoc = bateriaActual < UmbralSeguridadLiFePO4 ? 0.5f : 1.0f;
        float vBase = Mathf.Max(0.5f, velocidadBase);
        float vVacioEff = Mathf.Max(0.15f, vBase * factorVelSoc);
        float vCargaEff = Mathf.Max(0.15f, ModeloCicloETA.CalcularVelocidadTransporteParaPeso(pesoKg, vBase, CoeficientePesoNominal) * factorVelSoc);

        float tiempoIda = distanciaIda > 0f ? (distanciaIda / vVacioEff) : 0f;
        float tiempoVuelta = 0f;
        float tiempoElev = 0f;
        if (distanciaVuelta > 0f)
        {
            float dRampa = desnivel > 0f ? Mathf.Min(distanciaVuelta, LongitudRampaCamionM) : 0f;
            float dPlano = Mathf.Max(0f, distanciaVuelta - dRampa);
            float fSubida = ModeloCicloETA.CalcularFactorVelocidadRampa(true, true, true, pesoKg);
            tiempoVuelta = (dPlano / vCargaEff) + (dRampa > 0f ? (dRampa / Mathf.Max(0.10f, vCargaEff * fSubida)) : 0f);
            tiempoElev = DuracionElevacionCicloReferenciaSeg;
        }

        float gastoIda = CalcularConsumoTramo(distanciaIda, pesoKg, coefVacio, coefCarga, false, 1.0f);
        float gastoVuelta = CalcularConsumoTramo(distanciaVuelta, pesoKg, coefVacio, coefCarga, true, RuidoTermicoMax);
        float gastoOperativoCiclo = distanciaVuelta > 0f
            ? (CalcularConsumoElevacionPct(tiempoElev, pesoKg) + CalcularConsumoAscensoGravitacionalPct(desnivel, pesoKg))
            : 0f;
        float gastoIdle = (tiempoIda + tiempoVuelta + tiempoElev) * Mathf.Max(0f, consumoIdlePctSeg);
        float gastoProyectadoTotal = gastoIda + gastoVuelta + gastoOperativoCiclo + gastoIdle;

        bateriaRestanteEstimada = bateriaActual - gastoProyectadoTotal;
        return bateriaRestanteEstimada >= UmbralSeguridadLiFePO4;
    }

    public static bool EvaluarViabilidadEntregaEscalon6(
        float bateriaActual,
        bool muelleAbierto,
        float distanciaRestanteMuelle,
        float pesoKg,
        float coefVacio,
        float coefCarga,
        out float bateriaRestanteTrasEntrega,
        out string motivoNoViable,
        float consumoIdlePctSeg = ConsumoIdleDefault,
        float desnivelRestanteM = -1f,
        float velocidadBase = VelocidadMaximaNominalKMF)
    {
        if (!muelleAbierto)
        {
            bateriaRestanteTrasEntrega = bateriaActual;
            motivoNoViable = "Muelle de destino cerrado/clausurado";
            return false;
        }

        float desnivel = desnivelRestanteM >= 0f
            ? desnivelRestanteM
            : (distanciaRestanteMuelle > 0f ? DesnivelRampaCamionM : 0f);
        float factorVelSoc = bateriaActual < UmbralSeguridadLiFePO4 ? 0.5f : 1.0f;
        float vBase = Mathf.Max(0.5f, velocidadBase);
        float vCargaEff = Mathf.Max(0.15f, ModeloCicloETA.CalcularVelocidadTransporteParaPeso(pesoKg, vBase, CoeficientePesoNominal) * factorVelSoc);

        float tiempoMuelle = 0f;
        float tiempoElev = 0f;
        float gastoMuelle = CalcularConsumoTramo(distanciaRestanteMuelle, pesoKg, coefVacio, coefCarga, true, RuidoTermicoMax);
        if (distanciaRestanteMuelle > 0f)
        {
            float dRampa = desnivel > 0f ? Mathf.Min(distanciaRestanteMuelle, LongitudRampaCamionM) : 0f;
            float dPlano = Mathf.Max(0f, distanciaRestanteMuelle - dRampa);
            float fSubida = ModeloCicloETA.CalcularFactorVelocidadRampa(true, true, true, pesoKg);
            tiempoMuelle = (dPlano / vCargaEff) + (dRampa > 0f ? (dRampa / Mathf.Max(0.10f, vCargaEff * fSubida)) : 0f);
            tiempoElev = DuracionElevacionEntregaSeg;
            gastoMuelle += CalcularConsumoElevacionPct(tiempoElev, pesoKg)
                         + CalcularConsumoAscensoGravitacionalPct(desnivel, pesoKg);
        }

        gastoMuelle += (tiempoMuelle + tiempoElev) * Mathf.Max(0f, consumoIdlePctSeg);
        bateriaRestanteTrasEntrega = bateriaActual - gastoMuelle;
        float pisoMinimo = UmbralApagadoInminente3 + ReservaSeguridadEscalon6;
        if (bateriaRestanteTrasEntrega <= pisoMinimo)
        {
            motivoNoViable = $"Energía proyectada tras entrega ({bateriaRestanteTrasEntrega:F2}%) insuficiente (requiere > {pisoMinimo:F2}%)";
            return false;
        }

        motivoNoViable = string.Empty;
        return true;
    }

    public static bool EvaluarViabilidadRetornoPad(
        float bateriaActual,
        float distanciaPad,
        float yActual,
        float yDestinoPad,
        float coefVacio,
        float coefCarga,
        float consumoIdlePctSeg,
        out float bateriaRestanteEstimada,
        float velocidadBase = VelocidadMaximaNominalKMF,
        float margenSobreCorte3 = 0.30f)
    {
        float dist = Mathf.Max(0f, distanciaPad);
        float dhAscenso = Mathf.Max(0f, yDestinoPad - yActual);
        bool enDescenso = yActual > (yDestinoPad + 0.10f);
        float dRampa = (dhAscenso > 0.05f || enDescenso) ? Mathf.Min(dist, LongitudRampaCamionM) : 0f;
        float dPlano = Mathf.Max(0f, dist - dRampa);

        float factorVelSoc = bateriaActual < UmbralSeguridadLiFePO4 ? 0.5f : 1.0f;
        float vVacioEff = Mathf.Max(0.15f, Mathf.Max(0.5f, velocidadBase) * factorVelSoc);
        float fVelRampa = enDescenso
            ? FactorVelocidadDescensoRampa
            : (dhAscenso > 0.05f ? ModeloCicloETA.CalcularFactorVelocidadRampa(true, true, false, 0f) : 1.0f);

        float tiempoRetorno = (dPlano / vVacioEff) + (dRampa > 0f ? (dRampa / Mathf.Max(0.10f, vVacioEff * fVelRampa)) : 0f);
        float gastoPlano = CalcularConsumoDesplazamientoPct(dPlano, 0f, 0f, coefVacio, coefCarga, false, false, false, 1.0f);
        float gastoRampa = dRampa > 0f
            ? CalcularConsumoDesplazamientoPct(
                dRampa,
                dhAscenso,
                0f,
                coefVacio,
                coefCarga,
                false,
                true,
                !enDescenso && dhAscenso > 0.05f,
                1.0f)
            : 0f;
        float gastoIdle = tiempoRetorno * Mathf.Max(0f, consumoIdlePctSeg);

        bateriaRestanteEstimada = bateriaActual - (gastoPlano + gastoRampa + gastoIdle);
        return bateriaRestanteEstimada > (UmbralApagadoInminente3 + margenSobreCorte3);
    }
}
