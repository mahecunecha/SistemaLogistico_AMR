using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace ProyectoBodega.Tests.EditMode
{
    public class AdmisionSLATests
    {
        private readonly List<GameObject> objetosTemporales = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            RelojSimuladorTurno.ReiniciarRelojTurno(0.0f);
            for (int i = objetosTemporales.Count - 1; i >= 0; i--)
            {
                if (objetosTemporales[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(objetosTemporales[i]);
                }
            }
            objetosTemporales.Clear();
        }

        private RobotManagerEVE CrearEVE()
        {
            GameObject go = new GameObject("Test_RobotManagerEVE_SLA");
            objetosTemporales.Add(go);
            RobotManagerEVE eve = go.AddComponent<RobotManagerEVE>();
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(3.0f);
            eve.palletsEnColaWMS = 0;
            eve.flotaEscaladaDual = false;
            return eve;
        }

        private static Manifiesto CrearManifiestoLote(string idLote, int totalPallets)
        {
            return new Manifiesto
            {
                tipo_contrato = Manifiesto.ContratoPlantilla,
                id_lote = idLote,
                total_pallets = totalPallets,
                peso_total_kg = totalPallets * 850f,
                pedidos = new List<Pedido>
                {
                    new Pedido
                    {
                        id_pallet = "PAL-8491",
                        nombre_producto = "Aguila Lata",
                        codigo_sku = "AGU-RUB-330",
                        peso_kg = 850f,
                        coordenada_bodega = "P1-C1-F1"
                    }
                }
            };
        }

        [Test]
        public void EvaluarIngestaAutonoma_TresUmbralesIndividuales_30_260_450()
        {
            RobotManagerEVE eve30 = CrearEVE();
            eve30.EvaluarIngestaAutonoma(CrearManifiestoLote("LOTE-ERP-030", 30));
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Aprobado1AMR, eve30.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(30, eve30.palletsEnColaWMS);
            Assert.IsFalse(eve30.flotaEscaladaDual);
            Assert.AreEqual(1, eve30.UltimaEvaluacionSLA.AMRRequeridos);

            // Con 5.0h restantes y tasa física 16.2/32.4 pal/h: techo 1 AMR = 81 pal, techo 2 AMRs = 162 pal
            RobotManagerEVE eve120 = CrearEVE();
            eve120.EvaluarIngestaAutonoma(CrearManifiestoLote("LOTE-ERP-120", 120));
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.EscaladoDual2AMRs, eve120.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(120, eve120.palletsEnColaWMS);
            Assert.IsTrue(eve120.flotaEscaladaDual);
            Assert.AreEqual(2, eve120.UltimaEvaluacionSLA.AMRRequeridos);

            RobotManagerEVE eve450 = CrearEVE();
            eve450.EvaluarIngestaAutonoma(CrearManifiestoLote("LOTE-ERP-450", 450));
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Rechazado, eve450.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(0, eve450.palletsEnColaWMS);
            Assert.IsFalse(eve450.flotaEscaladaDual);
            Assert.AreEqual(6, eve450.UltimaEvaluacionSLA.AMRRequeridos);
            Assert.IsNotEmpty(eve450.UltimaEvaluacionSLA.FeedbackTecnico);
            StringAssert.Contains("6 AMRs en piso", eve450.UltimaEvaluacionSLA.FeedbackTecnico);
        }

        [Test]
        public void EvaluarIngestaAutonoma_AcumulacionEnMismoTurno_EscalaYRechazaConservandoCola()
        {
            RobotManagerEVE eve = CrearEVE();

            eve.EvaluarIngestaAutonoma(CrearManifiestoLote("LOTE-1", 30));
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Aprobado1AMR, eve.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(30, eve.palletsEnColaWMS);
            Assert.IsFalse(eve.flotaEscaladaDual);

            eve.EvaluarIngestaAutonoma(CrearManifiestoLote("LOTE-2", 100));
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.EscaladoDual2AMRs, eve.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(130, eve.palletsEnColaWMS);
            Assert.IsTrue(eve.flotaEscaladaDual);

            eve.EvaluarIngestaAutonoma(CrearManifiestoLote("LOTE-3", 50));
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Rechazado, eve.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(130, eve.palletsEnColaWMS);
            Assert.IsTrue(eve.flotaEscaladaDual);
            Assert.IsNotEmpty(eve.UltimaEvaluacionSLA.FeedbackTecnico);
        }

        [Test]
        public void CalcularEvaluacionSLA_HorasRealesRestantesYBloqueoPorFaltaSoporte()
        {
            var evalInicio = RobotManagerEVE.CalcularEvaluacionSLA(0, 30, 0.0f);
            Assert.AreEqual(8.0f, evalInicio.HorasRestantes, 1e-4f);
            Assert.AreEqual(129.6f, evalInicio.Capacidad1AMR, 1e-2f);
            Assert.AreEqual(259.2f, evalInicio.Capacidad2AMRs, 1e-2f);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Aprobado1AMR, evalInicio.Decision);

            var evalMedia = RobotManagerEVE.CalcularEvaluacionSLA(0, 30, 3.5f);
            Assert.AreEqual(4.5f, evalMedia.HorasRestantes, 1e-4f);
            Assert.AreEqual(72.9f, evalMedia.Capacidad1AMR, 1e-2f);
            Assert.AreEqual(145.8f, evalMedia.Capacidad2AMRs, 1e-2f);

            var evalFinal = RobotManagerEVE.CalcularEvaluacionSLA(0, 12, 7.5f);
            Assert.AreEqual(0.5f, evalFinal.HorasRestantes, 1e-4f);
            Assert.AreEqual(8.1f, evalFinal.Capacidad1AMR, 1e-2f);
            Assert.AreEqual(16.2f, evalFinal.Capacidad2AMRs, 1e-2f);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.EscaladoDual2AMRs, evalFinal.Decision);

            var evalExcedeFinal = RobotManagerEVE.CalcularEvaluacionSLA(0, 20, 7.5f);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Rechazado, evalExcedeFinal.Decision);

            var evalBloqueoSoporte = RobotManagerEVE.CalcularEvaluacionSLA(
                10,
                20,
                1.0f,
                false,
                1,
                bloqueadoPorFaltaSoporte: true,
                motivoBloqueoSoporte: "Sin AMR de soporte disponible");
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Rechazado, evalBloqueoSoporte.Decision);
            StringAssert.Contains("BLOQUEO DE ADMISIÓN", evalBloqueoSoporte.FeedbackTecnico);
        }

        [Test]
        public void RelojSimuladorTurno_FormatoNocturnoYHorasRestantes_IndependienteSO()
        {
            RelojSimuladorTurno.ReiniciarRelojTurno();
            Assert.AreEqual("18:00:00", RelojSimuladorTurno.HoraActualFormateada);
            Assert.AreEqual("08:00:00", RelojSimuladorTurno.TiempoRestanteFormateado);
            Assert.AreEqual(8.0f, RelojSimuladorTurno.HorasRestantesHastaCierre, 1e-4f);
            Assert.IsFalse(RelojSimuladorTurno.TurnoSuperoCierre);
            StringAssert.DoesNotContain("AM", RelojSimuladorTurno.HoraActualFormateada);
            StringAssert.DoesNotContain("PM", RelojSimuladorTurno.HoraActualFormateada);

            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(4.0f);
            Assert.AreEqual("22:00:00", RelojSimuladorTurno.HoraActualFormateada);
            Assert.AreEqual("04:00:00", RelojSimuladorTurno.TiempoRestanteFormateado);
            Assert.AreEqual(4.0f, RelojSimuladorTurno.HorasRestantesHastaCierre, 1e-4f);
            Assert.IsFalse(RelojSimuladorTurno.TurnoSuperoCierre);

            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(6.0f);
            Assert.AreEqual("00:00:00", RelojSimuladorTurno.HoraActualFormateada);
            Assert.AreEqual("02:00:00", RelojSimuladorTurno.TiempoRestanteFormateado);
            Assert.AreEqual(2.0f, RelojSimuladorTurno.HorasRestantesHastaCierre, 1e-4f);
            Assert.IsFalse(RelojSimuladorTurno.TurnoSuperoCierre);

            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(7.5f);
            Assert.AreEqual("01:30:00", RelojSimuladorTurno.HoraActualFormateada);
            Assert.AreEqual("00:30:00", RelojSimuladorTurno.TiempoRestanteFormateado);
            Assert.AreEqual(0.5f, RelojSimuladorTurno.HorasRestantesHastaCierre, 1e-4f);
            Assert.IsFalse(RelojSimuladorTurno.TurnoSuperoCierre);

            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(8.0f);
            Assert.AreEqual("02:00:00", RelojSimuladorTurno.HoraActualFormateada);
            Assert.AreEqual("00:00:00", RelojSimuladorTurno.TiempoRestanteFormateado);
            Assert.AreEqual(0.0f, RelojSimuladorTurno.HorasRestantesHastaCierre, 1e-4f);
            Assert.IsTrue(RelojSimuladorTurno.TurnoSuperoCierre);
        }

        [Test]
        public void RelojSimuladorTurno_AcumuladorDeterministaSegundos_Avance1a1SinSaltoComprimido()
        {
            RelojSimuladorTurno.ReiniciarRelojTurno();
            Assert.AreEqual(0.0, RelojSimuladorTurno.SegundosTranscurridos, 1e-9);
            Assert.AreEqual(0L, RelojSimuladorTurno.SegundosTranscurridosEnteros);
            Assert.AreEqual(28800L, RelojSimuladorTurno.SegundosRestantesEnteros);
            Assert.AreEqual("18:00:00", RelojSimuladorTurno.HoraActualFormateada);
            Assert.AreEqual("08:00:00", RelojSimuladorTurno.TiempoRestanteFormateado);
            StringAssert.DoesNotContain("AM", RelojSimuladorTurno.HoraActualFormateada);
            StringAssert.DoesNotContain("PM", RelojSimuladorTurno.HoraActualFormateada);

            for (int i = 0; i < 600; i++)
            {
                Assert.IsTrue(RelojSimuladorTurno.AvanzarTickSiTurnoActivo(true, false, 1.0 / 60.0));
            }

            Assert.AreEqual(10L, RelojSimuladorTurno.SegundosTranscurridosEnteros);
            Assert.AreEqual("18:00:10", RelojSimuladorTurno.HoraActualFormateada);
            Assert.AreEqual("07:59:50", RelojSimuladorTurno.TiempoRestanteFormateado);

            Assert.IsTrue(RelojSimuladorTurno.AvanzarTickSiTurnoActivo(true, false, 23.0));
            Assert.AreEqual(33L, RelojSimuladorTurno.SegundosTranscurridosEnteros);
            Assert.AreEqual("18:00:33", RelojSimuladorTurno.HoraActualFormateada);
            Assert.AreEqual("07:59:27", RelojSimuladorTurno.TiempoRestanteFormateado);
        }

        [Test]
        public void RelojSimuladorTurno_ControlEstrictoStandbyPausaYCierre8Horas()
        {
            RelojSimuladorTurno.ReiniciarRelojTurno();

            Assert.IsFalse(RelojSimuladorTurno.AvanzarTickSiTurnoActivo(false, false, 120.0));
            Assert.AreEqual("18:00:00", RelojSimuladorTurno.HoraActualFormateada);
            Assert.AreEqual("08:00:00", RelojSimuladorTurno.TiempoRestanteFormateado);

            Assert.IsTrue(RelojSimuladorTurno.AvanzarTickSiTurnoActivo(true, false, 3664.0));
            Assert.AreEqual("19:01:04", RelojSimuladorTurno.HoraActualFormateada);
            Assert.AreEqual("06:58:56", RelojSimuladorTurno.TiempoRestanteFormateado);

            Assert.IsFalse(RelojSimuladorTurno.AvanzarTickSiTurnoActivo(true, true, 600.0));
            Assert.AreEqual("19:01:04", RelojSimuladorTurno.HoraActualFormateada);
            Assert.AreEqual("06:58:56", RelojSimuladorTurno.TiempoRestanteFormateado);

            Assert.IsFalse(RelojSimuladorTurno.AvanzarTickSiTurnoActivo(true, false, double.NaN));
            Assert.IsFalse(RelojSimuladorTurno.AvanzarTickSiTurnoActivo(true, false, double.PositiveInfinity));
            Assert.IsFalse(RelojSimuladorTurno.AvanzarTickSiTurnoActivo(true, false, -15.0));
            Assert.AreEqual("19:01:04", RelojSimuladorTurno.HoraActualFormateada);

            Assert.IsTrue(RelojSimuladorTurno.AvanzarTickSiTurnoActivo(true, false, 30000.0));
            Assert.AreEqual(28800.0, RelojSimuladorTurno.SegundosTranscurridos, 1e-9);
            Assert.AreEqual("02:00:00", RelojSimuladorTurno.HoraActualFormateada);
            Assert.AreEqual("00:00:00", RelojSimuladorTurno.TiempoRestanteFormateado);
            Assert.IsTrue(RelojSimuladorTurno.TurnoSuperoCierre);
            Assert.IsFalse(RelojSimuladorTurno.AvanzarTickSiTurnoActivo(true, false, 10.0));
        }

        [Test]
        public void EvaluarIngestaAutonoma_FlotaDosAMRsSinSoporteTercero_CalculaCapacidadRealDe2AMRs()
        {
            GameObject goEve = new GameObject("Test_EVE_2AMRs");
            objetosTemporales.Add(goEve);
            RobotManagerEVE eve = goEve.AddComponent<RobotManagerEVE>();
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(3.0f); // Restan 5.0h -> 2 AMRs = 162 pallets (sin restar el 2o AMR como reserva)
            eve.palletsEnColaWMS = 0;
            eve.flotaEscaladaDual = false;

            GameObject goR1 = new GameObject("Test_AMR_01");
            objetosTemporales.Add(goR1);
            RobotAMR r1 = goR1.AddComponent<RobotAMR>();
            r1.idRobot = "AMR-01";
            r1.estadoActual = RobotAMR.EstadoRobot.Inactivo;

            GameObject goR2 = new GameObject("Test_AMR_02");
            objetosTemporales.Add(goR2);
            RobotAMR r2 = goR2.AddComponent<RobotAMR>();
            r2.idRobot = "AMR-02";
            r2.estadoActual = RobotAMR.EstadoRobot.Inactivo;

            eve.robotAMR_01 = r1;
            eve.robotAMR_02 = r2;
            eve.robotAMR_03 = null; // Sin 3er AMR dedicado de soporte

            eve.ObtenerEstadoFlotaReal(out int amrsOperativosPiso, out bool tieneSoporteDedicado);
            Assert.AreEqual(2, amrsOperativosPiso);
            Assert.IsFalse(tieneSoporteDedicado);
            Assert.IsFalse(eve.admisionNuevosPedidosBloqueada);

            // Con 120 pallets (> 81 de 1 AMR, <= 162 de 2 AMRs) debe aprobar con capacidad real de 2 AMRs
            eve.EvaluarIngestaAutonoma(CrearManifiestoLote("LOTE-2AMR-120", 120));
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.EscaladoDual2AMRs, eve.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(162f, eve.UltimaEvaluacionSLA.Capacidad2AMRs, 1e-2f);
            Assert.AreEqual(120, eve.palletsEnColaWMS);
        }

        [Test]
        public void CapacidadDisponibleYRechazoJSON_ActualizaCupoYDetallePesoTiempoBuzon()
        {
            RobotManagerEVE eve = CrearEVE();
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(3.0f); // Restan 5.0h -> techo 162 pallets
            eve.palletsEnColaWMS = 50;

            bool puede = eve.PuedeRecibirNuevosPedidos(out int cupoDisponible, out _);
            Assert.IsTrue(puede);
            Assert.AreEqual(112, cupoDisponible);

            eve.EvaluarIngestaAutonoma(CrearManifiestoLote("LOTE-EXCESO", 130));
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Rechazado, eve.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(112, eve.UltimaEvaluacionSLA.CupoDisponibleActual);
            StringAssert.Contains("112 pallets", eve.UltimaEvaluacionSLA.FeedbackTecnico);
            StringAssert.Contains("850–1250 kg", eve.UltimaEvaluacionSLA.FeedbackTecnico);
            StringAssert.Contains("1000 kg", eve.UltimaEvaluacionSLA.FeedbackTecnico);
            StringAssert.Contains("AMRs en piso", eve.UltimaEvaluacionSLA.FeedbackTecnico);

            // Saturar la cola al 100% -> cupo = 0 y botón bloqueado
            eve.palletsEnColaWMS = 162;
            Assert.IsFalse(eve.PuedeRecibirNuevosPedidos(out int cupoSaturado, out _));
            Assert.AreEqual(0, cupoSaturado);

            // Bloqueo por caída de soporte aunque haya margen horario -> cupo = 0
            eve.palletsEnColaWMS = 50;
            eve.ActivarBloqueoAdmisionNuevosPedidos("Soporte perdido en prueba");
            Assert.IsFalse(eve.PuedeRecibirNuevosPedidos(out int cupoBloqueado, out _));
            Assert.AreEqual(0, cupoBloqueado);
        }

        [Test]
        public void EficienciaUnitaria_Lote30Base1000Kg_MantieneUnSoloAMR()
        {
            float eta1Ideal = RobotManagerEVE.CalcularEficienciaUnitariaAMR(1000f, 80f, 30, 5.0f, 1);
            Assert.AreEqual(100.0f, eta1Ideal, 1e-2f);
            Assert.GreaterOrEqual(eta1Ideal, RobotManagerEVE.UmbralEficienciaSegundoAMR);

            // Cargas ligeras (850 / 870 kg) respetan techo estricto de 100.0%
            float etaLigero850 = RobotManagerEVE.CalcularEficienciaUnitariaAMR(850f, 80f, 30, 5.0f, 1);
            float etaLigero870 = RobotManagerEVE.CalcularEficienciaUnitariaAMR(870f, 80f, 30, 5.0f, 1);
            Assert.AreEqual(100.0f, etaLigero850, 1e-3f);
            Assert.AreEqual(100.0f, etaLigero870, 1e-3f);

            // Override / modo degradado reduce eficiencia exactamente al 50%
            float etaDegradado = RobotManagerEVE.CalcularEficienciaUnitariaAMR(1000f, 80f, 30, 5.0f, 1, RobotAMR.EstadoRobot.Transportando, modoDegradacion: true);
            Assert.AreEqual(50.0f, etaDegradado, 1e-3f);

            RobotManagerEVE eve = CrearEVE();
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(3.0f); // Restan 5.0h
            Manifiesto lote30Base = new Manifiesto
            {
                tipo_contrato = Manifiesto.ContratoPlantilla,
                id_lote = "LOTE-30-BASE",
                total_pallets = 30,
                peso_total_kg = 30000f,
                pedidos = new List<Pedido>
                {
                    new Pedido { id_pallet = "PAL-1000", nombre_producto = "Base", codigo_sku = "SKU-1000", peso_kg = 1000f, coordenada_bodega = "P1-C1-F1" }
                }
            };

            eve.EvaluarIngestaAutonoma(lote30Base);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Aprobado1AMR, eve.UltimaEvaluacionSLA.Decision);
            Assert.IsFalse(eve.flotaEscaladaDual);
            Assert.GreaterOrEqual(eve.EficienciaUnitariaAMR01, RobotManagerEVE.UmbralEficienciaSegundoAMR);
        }

        [Test]
        public void TelemetriaAMR_FormatearETASeguro_NuncaRetornaInfinitoNiNaN()
        {
            Assert.AreEqual(TelemetriaAMR.TextoETACalculando, TelemetriaAMR.FormatearETASeguro(float.PositiveInfinity, 3.5f, false));
            Assert.AreEqual(TelemetriaAMR.TextoETACalculando, TelemetriaAMR.FormatearETASeguro(float.NegativeInfinity, 3.5f, false));
            Assert.AreEqual(TelemetriaAMR.TextoETACalculando, TelemetriaAMR.FormatearETASeguro(float.NaN, 3.5f, false));
            Assert.AreEqual(TelemetriaAMR.TextoETACalculando, TelemetriaAMR.FormatearETASeguro(25f, float.NaN, false));
            Assert.AreEqual(TelemetriaAMR.TextoETACalculando, TelemetriaAMR.FormatearETASeguro(25f, 1.5f, true));
            Assert.AreEqual(TelemetriaAMR.TextoETACalculando, TelemetriaAMR.FormatearETASeguro(25f, 0.05f, false));
            Assert.AreEqual(TelemetriaAMR.TextoETACalculando, TelemetriaAMR.FormatearETASeguro(0.2f, 1.5f, false));

            string valido = TelemetriaAMR.FormatearETASeguro(45f, 1.5f, false);
            Assert.AreEqual("ETA: 30.0s", valido);
            StringAssert.DoesNotContain("Infinito", valido);
            StringAssert.DoesNotContain("NaN", valido);
        }

        [Test]
        public void EficienciaUnitaria_Lote260OCargaPesada1250Kg_ActivaSegundoAMR()
        {
            // La eficiencia operativa pura no depende del tamaño de la cola, sino del desempeño físico de la máquina;
            // la presión de cola activa el segundo AMR a través de la holgura SLA.
            float eta1Lote260 = RobotManagerEVE.CalcularEficienciaUnitariaAMR(1000f, 80f, 260, 5.0f, 1);
            Assert.AreEqual(100.0f, eta1Lote260, 1e-2f);
            Assert.Less(RobotManagerEVE.CalcularFactorHolguraTemporalSLA(260, 5.0f, 1), RobotManagerEVE.UmbralEficienciaSegundoAMR / 100f);

            float eta1Pesado1250 = RobotManagerEVE.CalcularEficienciaUnitariaAMR(1250f, 80f, 30, 5.0f, 1);
            Assert.Less(eta1Pesado1250, RobotManagerEVE.UmbralEficienciaSegundoAMR);

            RobotManagerEVE eve = CrearEVE();
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(3.0f); // Restan 5.0h
            Manifiesto lote30Pesado = new Manifiesto
            {
                tipo_contrato = Manifiesto.ContratoPlantilla,
                id_lote = "LOTE-30-PESADO",
                total_pallets = 30,
                peso_total_kg = 37500f,
                pedidos = new List<Pedido>
                {
                    new Pedido { id_pallet = "PAL-1250", nombre_producto = "Barril Pesado", codigo_sku = "OKT-BAR-50L", peso_kg = 1250f, coordenada_bodega = "P2-C4-F1" }
                }
            };

            eve.EvaluarIngestaAutonoma(lote30Pesado);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.EscaladoDual2AMRs, eve.UltimaEvaluacionSLA.Decision);
            Assert.IsTrue(eve.flotaEscaladaDual);
            Assert.AreEqual(2, eve.UltimaEvaluacionSLA.AMRRequeridos);
        }

        [Test]
        public void EficienciaPromedioDual_Bajo78PorCiento_GeneraDiagnosticoBuzonSinDetenerTurno()
        {
            RobotManagerEVE eve = CrearEVE();
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(3.0f); // Restan 5.0h
            eve.turnoIniciado = true;
            eve.ReiniciarContadoresIncidentesTurno();
            eve.palletsEnColaWMS = 60;
            eve.flotaEscaladaDual = true;

            GameObject goR1 = new GameObject("Test_AMR_01_Dual");
            objetosTemporales.Add(goR1);
            RobotAMR r1 = goR1.AddComponent<RobotAMR>();
            r1.idRobot = "AMR-01";
            r1.bateriaActual = 30.0f;
            r1.estadoActual = RobotAMR.EstadoRobot.Transportando;

            GameObject goR2 = new GameObject("Test_AMR_02_Dual");
            objetosTemporales.Add(goR2);
            RobotAMR r2 = goR2.AddComponent<RobotAMR>();
            r2.idRobot = "AMR-02";
            r2.bateriaActual = 30.0f;
            r2.estadoActual = RobotAMR.EstadoRobot.Transportando;

            eve.robotAMR_01 = r1;
            eve.robotAMR_02 = r2;

            // Inyectar pedido pesado en ambos AMRs (~1250 kg con 30% SoC -> ~60.35% < 78.0%)
            eve.EvaluarEficienciaOperativaYEscalamiento(new Pedido { id_pallet = "PAL-P1", peso_kg = 1250f }, permitirDespachoInmediato: false);

            Assert.Less(eve.EficienciaPromedioDual, RobotManagerEVE.UmbralEficienciaDualBuzon);
            Assert.IsTrue(eve.AlertaEficienciaDualActiva);
            Assert.IsNotEmpty(eve.UltimoDiagnosticoEficienciaDual);
            StringAssert.Contains("AMR-01", eve.UltimoDiagnosticoEficienciaDual);
            StringAssert.Contains("AMR-02", eve.UltimoDiagnosticoEficienciaDual);
            StringAssert.Contains("AMR-03", eve.UltimoDiagnosticoEficienciaDual);
            Assert.IsFalse(eve.operacionDetenidaPorSeguridad);
            Assert.IsFalse(eve.turnoEnFaseCritica);
            Assert.IsTrue(eve.turnoIniciado);
        }

        [Test]
        public void BuzonSupervisorYContingenciaMuelle_NumeraHistorialYNoSobrescribeConPopupSLA()
        {
            DashboardUI uiPrevia = DashboardUI.Instance;
            ModuloDespachoTMS tmsPrevio = ModuloDespachoTMS.Instance;
            var propUi = typeof(DashboardUI).GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            var propTms = typeof(ModuloDespachoTMS).GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);

            try
            {
                GameObject goUi = new GameObject("Test_DashboardUI_Buzon");
                objetosTemporales.Add(goUi);
                DashboardUI ui = goUi.AddComponent<DashboardUI>();
                propUi?.SetValue(null, ui);

                GameObject goTms = new GameObject("Test_TMS_Buzon");
                objetosTemporales.Add(goTms);
                ModuloDespachoTMS tms = goTms.AddComponent<ModuloDespachoTMS>();
                propTms?.SetValue(null, tms);
                tms.muelleCamion01 = new GameObject("Test_M1").transform;
                tms.muelleCamion02 = new GameObject("Test_M2").transform;
                tms.muelleCamion03 = new GameObject("Test_M3").transform;
                objetosTemporales.Add(tms.muelleCamion01.gameObject);
                objetosTemporales.Add(tms.muelleCamion02.gameObject);
                objetosTemporales.Add(tms.muelleCamion03.gameObject);

                tms.ClausurarMuellePorIncidenteAMR(1, "Obstrucción prueba muelle 01", out int sig1);
                Assert.AreEqual(2, sig1);
                Assert.AreEqual(1, ui.HistorialFeedbackSupervisor.Count);
                StringAssert.Contains("Muelle_Camion_02", ui.HistorialFeedbackSupervisor[0]);

                tms.ClausurarMuellePorIncidenteAMR(2, "Obstrucción prueba muelle 02", out int sig2);
                Assert.AreEqual(3, sig2);
                Assert.AreEqual(2, ui.HistorialFeedbackSupervisor.Count);

                tms.ClausurarMuellePorIncidenteAMR(3, "Obstrucción prueba muelle 03", out int sig3);
                Assert.AreEqual(0, sig3);
                Assert.AreEqual(3, ui.HistorialFeedbackSupervisor.Count);
                StringAssert.Contains("BLOQUEO TOTAL DE MUELLES", ui.HistorialFeedbackSupervisor[2]);

                string listado = ui.ConstruirTextoHistorialBuzonNumerado();
                StringAssert.Contains("#1", listado);
                StringAssert.Contains("#2", listado);
                StringAssert.Contains("#3", listado);

                ui.AbrirVentanaBuzonSupervisor();
                Assert.IsNotNull(ui.panelBuzonSupervisor);
                Assert.IsTrue(ui.panelBuzonSupervisor.activeSelf);
                Assert.IsNotNull(ui.panelBuzonSupervisor.transform.Find("Scroll_Buzon_Supervisor/Viewport/Content_Buzon_Supervisor/Txt_Listado_Buzon_Supervisor"));

                ui.MostrarPopUpEjecutivoSLA("AVISO TRANSITORIO", "No debe cerrar ni sobrescribir el Buzón", 2.0f);
                Assert.IsTrue(ui.panelBuzonSupervisor.activeSelf);
                object listadoComp = ui.GetType().GetField("txtListadoBuzonSupervisor")?.GetValue(ui);
                Assert.IsNotNull(listadoComp);
                string textoRenderizado = listadoComp.GetType().GetProperty("text")?.GetValue(listadoComp) as string;
                StringAssert.Contains("#1", textoRenderizado);
                StringAssert.Contains("#3", textoRenderizado);
            }
            finally
            {
                propUi?.SetValue(null, uiPrevia);
                propTms?.SetValue(null, tmsPrevio);
            }
        }

        [Test]
        public void CierreYReinicioDeTurno_BloqueaDespachosMuestraPopupSeCierraTurnoEIluminaBotonReiniciar()
        {
            DashboardUI uiPrevia = DashboardUI.Instance;
            ModuloDespachoTMS tmsPrevio = ModuloDespachoTMS.Instance;
            var propUi = typeof(DashboardUI).GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            var propTms = typeof(ModuloDespachoTMS).GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);

            try
            {
                GameObject goUi = CrearObjetoTemporal("Test_DashboardUI_Cierre");
                DashboardUI ui = goUi.AddComponent<DashboardUI>();
                propUi?.SetValue(null, ui);
                ui.ConfigurarBarraOperativaInferior();

                GameObject goTms = CrearObjetoTemporal("Test_TMS_Cierre");
                ModuloDespachoTMS tms = goTms.AddComponent<ModuloDespachoTMS>();
                propTms?.SetValue(null, tms);
                tms.muelleCamion01 = CrearObjetoTemporal("M1_Cierre").transform;
                tms.muelleCamion02 = CrearObjetoTemporal("M2_Cierre").transform;
                tms.muelleCamion03 = CrearObjetoTemporal("M3_Cierre").transform;

                RobotManagerEVE eve = CrearEVE();
                eve.gestorTMS = tms;
                RobotAMR r1 = CrearObjetoTemporal("AMR01_Cierre").AddComponent<RobotAMR>();
                r1.idRobot = "AMR-01";
                r1.bateriaActual = 45.0f;
                r1.estadoActual = RobotAMR.EstadoRobot.Inactivo;
                eve.robotAMR_01 = r1;

                eve.IniciarTurno();
                ui.ConfigurarBarraOperativaInferior();
                Assert.IsFalse(eve.turnoCerrado);
                Assert.IsFalse(ui.IluminacionReiniciarTurnoActiva);

                eve.EvaluarIngestaAutonoma(CrearManifiestoLote("LOTE-CIERRE", 10));
                Assert.AreEqual(10, eve.palletsEnColaWMS);

                // Al llegar al cierre de jornada (02:00:00 / 8h), EVE cierra turno, detiene admisión, abre pop-up y alumbra botón
                RelojSimuladorTurno.EstablecerHoraSimuladorInterno(8.0f);
                Assert.IsTrue(eve.EvaluarCierreTurnoSiCorresponde());
                Assert.IsTrue(eve.turnoCerrado);
                Assert.IsFalse(eve.turnoIniciado);
                Assert.IsFalse(eve.PuedeRecibirNuevosPedidos(out _, out _));
                Assert.IsTrue(ui.PopupCierreTurnoActivo);
                object tituloComp = typeof(DashboardUI).GetField("txtTituloPopupSLA")?.GetValue(ui);
                Assert.IsNotNull(tituloComp);
                string tituloPopup = tituloComp.GetType().GetProperty("text")?.GetValue(tituloComp) as string;
                StringAssert.Contains("Se cierra turno", tituloPopup);
                Assert.IsTrue(ui.IluminacionReiniciarTurnoActiva);
                Assert.IsNotNull(ui.imgHaloReiniciarTurno);
                Assert.IsTrue(ui.imgHaloReiniciarTurno.gameObject.activeSelf);

                // Pulsar Reiniciar Turno limpia estado, apaga iluminación/pop-up y restaura reloj y flota
                ui.OnClickReiniciarTurno();
                Assert.IsFalse(eve.turnoCerrado);
                Assert.IsTrue(eve.turnoIniciado);
                Assert.AreEqual(0, eve.palletsEnColaWMS);
                Assert.IsFalse(ui.PopupCierreTurnoActivo);
                Assert.IsFalse(ui.IluminacionReiniciarTurnoActiva);
                Assert.IsFalse(ui.imgHaloReiniciarTurno.gameObject.activeSelf);
                Assert.AreEqual(80.0f, r1.bateriaActual, 1e-3f);
                Assert.AreEqual(RobotAMR.EstadoRobot.Inactivo, r1.estadoActual);
                Assert.AreEqual("18:00:00", RelojSimuladorTurno.HoraActualFormateada);
            }
            finally
            {
                propUi?.SetValue(null, uiPrevia);
                propTms?.SetValue(null, tmsPrevio);
            }
        }

        [Test]
        public void RelojOficialEVE_EsSoloLectura_NoExponeSetterPublico()
        {
            var propHora = typeof(RobotManagerEVE).GetProperty("horaTurnoActual");
            Assert.IsNotNull(propHora);
            Assert.IsFalse(propHora.CanWrite, "horaTurnoActual en RobotManagerEVE debe ser estrictamente de solo lectura.");

            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(2.5f);
            RobotManagerEVE eve = CrearEVE();
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(4.25f);
            Assert.AreEqual(4.25f, eve.horaTurnoActual, 1e-4f);
        }

        [Test]
        public void CierreTurnoEstricto_Solo3Causas_NoCierraPorColaVaciaConBloqueoAdmision_SiCierraCon3MuellesClausurados()
        {
            DashboardUI uiPrevia = DashboardUI.Instance;
            ModuloDespachoTMS tmsPrevio = ModuloDespachoTMS.Instance;
            var propUi = typeof(DashboardUI).GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            var propTms = typeof(ModuloDespachoTMS).GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);

            try
            {
                DashboardUI ui = CrearObjetoTemporal("Test_UI_3Causas").AddComponent<DashboardUI>();
                propUi?.SetValue(null, ui);

                ModuloDespachoTMS tms = CrearObjetoTemporal("Test_TMS_3Causas").AddComponent<ModuloDespachoTMS>();
                propTms?.SetValue(null, tms);
                tms.muelleCamion01 = CrearObjetoTemporal("M1_3C").transform;
                tms.muelleCamion02 = CrearObjetoTemporal("M2_3C").transform;
                tms.muelleCamion03 = CrearObjetoTemporal("M3_3C").transform;

                RobotManagerEVE eve = CrearEVE();
                eve.gestorTMS = tms;
                RelojSimuladorTurno.EstablecerHoraSimuladorInterno(1.0f);

                RobotAMR r1 = CrearObjetoTemporal("AMR01_3C").AddComponent<RobotAMR>();
                r1.idRobot = "AMR-01";
                r1.bateriaActual = 80f;
                r1.estadoActual = RobotAMR.EstadoRobot.Inactivo;
                eve.robotAMR_01 = r1;

                eve.IniciarTurno();
                eve.ActivarBloqueoAdmisionNuevosPedidos("Bloqueo de prueba continuidad");
                eve.palletsEnColaWMS = 0;

                // Incluso con admisión bloqueada y cola vacía, si queda >= 1 AMR, >= 1 muelle no clausurado y < 8h, NO cierra el turno
                Assert.IsFalse(eve.EvaluarCierreTurnoSiCorresponde());
                Assert.IsFalse(eve.turnoCerrado);

                // Clausurar muelles 01 y 02: queda muelle 03 sin clausura -> turno sigue abierto
                tms.ClausurarMuellePorIncidenteAMR(1, "Falla muelle 01", out _);
                tms.ClausurarMuellePorIncidenteAMR(2, "Falla muelle 02", out _);
                Assert.IsFalse(tms.TodosLosMuellesClausuradosPorIncidente());
                Assert.IsFalse(eve.EvaluarCierreTurnoSiCorresponde());
                Assert.IsFalse(eve.turnoCerrado);

                // Clausurar muelle 03 (los 3 muelles clausurados por incidente) -> cierre estricto del turno
                tms.ClausurarMuellePorIncidenteAMR(3, "Falla muelle 03", out _);
                Assert.IsTrue(tms.TodosLosMuellesClausuradosPorIncidente());
                Assert.IsTrue(eve.EvaluarCierreTurnoSiCorresponde());
                Assert.IsTrue(eve.turnoCerrado);

                // El Buzón sigue accesible tras el cierre del turno
                ui.AbrirVentanaBuzonSupervisor();
                Assert.IsNotNull(ui.panelBuzonSupervisor);
                Assert.IsTrue(ui.panelBuzonSupervisor.activeSelf);
            }
            finally
            {
                propUi?.SetValue(null, uiPrevia);
                propTms?.SetValue(null, tmsPrevio);
            }
        }

        [Test]
        public void RiesgoSLAColaVsTiempoRestante_EnviaAlertaBuzonSinDetenerTurno()
        {
            DashboardUI uiPrevia = DashboardUI.Instance;
            var propUi = typeof(DashboardUI).GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);

            try
            {
                DashboardUI ui = CrearObjetoTemporal("Test_UI_RiesgoSLA").AddComponent<DashboardUI>();
                propUi?.SetValue(null, ui);

                RobotManagerEVE eve = CrearEVE();
                RobotAMR r1 = CrearObjetoTemporal("AMR01_Riesgo").AddComponent<RobotAMR>();
                r1.idRobot = "AMR-01";
                r1.bateriaActual = 18.0f;
                r1.estadoActual = RobotAMR.EstadoRobot.Transportando;
                eve.robotAMR_01 = r1;

                eve.IniciarTurno();
                RelojSimuladorTurno.EstablecerHoraSimuladorInterno(7.5f); // 0.5h restantes
                eve.palletsEnColaWMS = 50; // Excede capacidad restante
                eve.EvaluarEficienciaOperativaYEscalamiento(null, permitirDespachoInmediato: false);
                eve.EvaluarRiesgoCumplimientoColaEnTurno();

                Assert.IsFalse(eve.turnoCerrado);
                Assert.IsFalse(eve.operacionDetenidaPorSeguridad);
                bool encontroAlertaRiesgo = false;
                for (int i = 0; i < ui.HistorialFeedbackSupervisor.Count; i++)
                {
                    if (ui.HistorialFeedbackSupervisor[i].Contains("[RIESGO SLA"))
                    {
                        encontroAlertaRiesgo = true;
                        break;
                    }
                }
                Assert.IsTrue(encontroAlertaRiesgo);
            }
            finally
            {
                propUi?.SetValue(null, uiPrevia);
            }
        }

        [Test]
        public void EficienciaFlota_IncluyeAMR03_YMediaPesos1000Kg_YRespetaPesosExplicitos()
        {
            // Verificar media exacta de 1000 kg sobre los 6 estratos (con variacionJitter = 0)
            float sumaPesos = 0f;
            for (int i = 0; i < 6; i++)
            {
                sumaPesos += RobotManagerEVE.GenerarPesoIndustrialPedido(i, 0);
            }
            Assert.AreEqual(1000.0f, sumaPesos / 6.0f, 15.0f);

            // Verificar cálculo con AMR-03 activo y pesos explícitos (<1150 kg) respetados
            RobotManagerEVE eve = CrearEVE();
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(0.0f);
            eve.IniciarTurno();

            RobotAMR r1 = CrearObjetoTemporal("AMR01_Eff3").AddComponent<RobotAMR>();
            r1.idRobot = "AMR-01";
            r1.bateriaActual = 80f;
            r1.estadoActual = RobotAMR.EstadoRobot.FueraDeServicio_Danado;

            RobotAMR r2 = CrearObjetoTemporal("AMR02_Eff3").AddComponent<RobotAMR>();
            r2.idRobot = "AMR-02";
            r2.bateriaActual = 80f;
            r2.estadoActual = RobotAMR.EstadoRobot.Transportando;

            RobotAMR r3 = CrearObjetoTemporal("AMR03_Eff3").AddComponent<RobotAMR>();
            r3.idRobot = "AMR-03";
            r3.bateriaActual = 35f;
            r3.estadoActual = RobotAMR.EstadoRobot.Transportando;

            eve.robotAMR_01 = r1;
            eve.robotAMR_02 = r2;
            eve.robotAMR_03 = r3;
            eve.flotaEscaladaDual = true;
            eve.palletsEnColaWMS = 20;
            Assert.IsTrue(eve.AutorizarDespliegueEmergenciaAMR03("Falla HW AMR-01 (test)"));
            Assert.IsTrue(eve.PuedeOperarAMR03EnPista());

            eve.EvaluarEficienciaOperativaYEscalamiento(new Pedido { id_pallet = "PAL-900", peso_kg = 900f }, permitirDespachoInmediato: false);
            Assert.Less(eve.EficienciaUnitariaAMR03, eve.EficienciaUnitariaAMR02);
            Assert.AreEqual((eve.EficienciaUnitariaAMR02 + eve.EficienciaUnitariaAMR03) * 0.5f, eve.EficienciaPromedioDual, 0.1f);
        }

        private static string LeerManifiestoStreamingAssets(string rutaRelativa)
        {
            string ruta = Path.Combine(Application.streamingAssetsPath, rutaRelativa);
            Assert.IsTrue(File.Exists(ruta), $"No se encontró manifiesto en: {ruta}");
            return File.ReadAllText(ruta);
        }

        private void ConfigurarFlotaTresAMRs(RobotManagerEVE eve, out RobotAMR r1, out RobotAMR r2, out RobotAMR r3, string sufijo)
        {
            r1 = CrearObjetoTemporal($"AMR01_{sufijo}").AddComponent<RobotAMR>();
            r1.idRobot = "AMR-01";
            r1.bateriaActual = 80f;
            r1.estadoActual = RobotAMR.EstadoRobot.Inactivo;

            r2 = CrearObjetoTemporal($"AMR02_{sufijo}").AddComponent<RobotAMR>();
            r2.idRobot = "AMR-02";
            r2.bateriaActual = 80f;
            r2.estadoActual = RobotAMR.EstadoRobot.Inactivo;

            r3 = CrearObjetoTemporal($"AMR03_{sufijo}").AddComponent<RobotAMR>();
            r3.idRobot = "AMR-03";
            r3.bateriaActual = 80f;
            r3.estadoActual = RobotAMR.EstadoRobot.Inactivo;

            eve.robotAMR_01 = r1;
            eve.robotAMR_02 = r2;
            eve.robotAMR_03 = r3;
            eve.robotEjecutor = r1;
        }

        [Test]
        public void AMR03_BloqueadoEnInicioYReinicioTurno_NoSaleEnOperacionNormalNiDual()
        {
            RobotManagerEVE eve = CrearEVE();
            ConfigurarFlotaTresAMRs(eve, out RobotAMR r1, out RobotAMR r2, out RobotAMR r3, "LockM22");

            eve.IniciarTurno();
            Assert.IsFalse(eve.ModoEmergenciaAMR03Activo);
            Assert.IsFalse(eve.PuedeOperarAMR03EnPista());
            Assert.IsTrue(r3.EnReservaBanca);

            // 1) Operación normal (1 AMR): lote_30_pallets.json
            string json30 = LeerManifiestoStreamingAssets(Path.Combine("Bandeja_ERP", "01_Operativos", "lote_30_pallets.json"));
            Assert.IsTrue(RobotManagerEVE.TryParsearYValidarManifiesto(json30, null, out Manifiesto lote30, out string err30), err30);
            eve.EvaluarIngestaAutonoma(lote30);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Aprobado1AMR, eve.UltimaEvaluacionSLA.Decision);
            Assert.IsFalse(eve.ModoEmergenciaAMR03Activo);
            Assert.IsFalse(eve.PuedeOperarAMR03EnPista());
            Assert.IsTrue(r3.EnReservaBanca);
            Assert.AreEqual(RobotAMR.EstadoRobot.Inactivo, r3.estadoActual);

            // 2) Reinicio + Operación dual (2 AMRs): lote_120_pallets_dual.json (con 5.0h restantes)
            eve.ReiniciarTurnoCompleto();
            Assert.IsFalse(eve.ModoEmergenciaAMR03Activo);
            Assert.IsFalse(eve.PuedeOperarAMR03EnPista());
            Assert.IsTrue(r3.EnReservaBanca);

            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(3.0f);
            string json120 = LeerManifiestoStreamingAssets(Path.Combine("Bandeja_ERP", "01_Operativos", "lote_120_pallets_dual.json"));
            Assert.IsTrue(RobotManagerEVE.TryParsearYValidarManifiesto(json120, null, out Manifiesto lote120, out string err120), err120);
            eve.EvaluarIngestaAutonoma(lote120);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.EscaladoDual2AMRs, eve.UltimaEvaluacionSLA.Decision);
            Assert.IsTrue(eve.flotaEscaladaDual);
            Assert.IsFalse(eve.ModoEmergenciaAMR03Activo);
            Assert.IsFalse(eve.PuedeOperarAMR03EnPista());
            Assert.IsTrue(r3.EnReservaBanca);

            // 3) Reinicio + Alerta <78%: lote_pesado_2amr_alerta78.json
            eve.ReiniciarTurnoCompleto();
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(0.0f);
            string jsonPesado = LeerManifiestoStreamingAssets(Path.Combine("Bandeja_ERP", "02_Pruebas_Filtros", "lote_pesado_2amr_alerta78.json"));
            Assert.IsTrue(RobotManagerEVE.TryParsearYValidarManifiesto(jsonPesado, null, out Manifiesto lotePesado, out string errPesado), errPesado);
            eve.EvaluarIngestaAutonoma(lotePesado);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.EscaladoDual2AMRs, eve.UltimaEvaluacionSLA.Decision);
            Assert.IsTrue(eve.flotaEscaladaDual);
            Assert.Less(eve.EficienciaPromedioDual, RobotManagerEVE.UmbralEficienciaDualBuzon);
            Assert.IsFalse(eve.ModoEmergenciaAMR03Activo);
            Assert.IsFalse(eve.PuedeOperarAMR03EnPista());
            Assert.IsTrue(r3.EnReservaBanca);
            StringAssert.Contains("AMR-03", eve.UltimoDiagnosticoEficienciaDual);

            // 4) Reincorporación de AMR-03 sin contingencia titular permanece en reserva
            eve.ConfirmarReincorporacionAPista(r3);
            Assert.IsFalse(eve.ModoEmergenciaAMR03Activo);
            Assert.IsFalse(eve.PuedeOperarAMR03EnPista());
            Assert.IsTrue(r3.EnReservaBanca);

            // 5) Relevo <20% con otro titular libre y sano (AMR-02) NO despierta a AMR-03
            r1.InducirInterrupcionPreventivaBateria(19.5f);
            eve.amrEnAlertaBateria20 = r1;
            r2.estadoActual = RobotAMR.EstadoRobot.Inactivo;
            r2.bateriaActual = 80f;
            eve.EjecutarRelevoFlota24_7();
            Assert.IsFalse(eve.ModoEmergenciaAMR03Activo);
            Assert.IsFalse(eve.PuedeOperarAMR03EnPista());
            Assert.IsTrue(r3.EnReservaBanca);
        }

        [Test]
        public void AMR03_AutorizadoSoloAnteContingenciaTitular_YReplegadoAlRecuperarse()
        {
            RobotManagerEVE eve = CrearEVE();
            ConfigurarFlotaTresAMRs(eve, out RobotAMR r1, out RobotAMR r2, out RobotAMR r3, "EmergM22");

            // A) Falla hardware irrecuperable en titular AMR-01 -> autoriza AMR-03
            eve.IniciarTurno();
            Assert.IsFalse(eve.PuedeOperarAMR03EnPista());
            r1.transform.position = new Vector3(5f, 0.25886f, -20f);
            eve.ReportarFallaHardwareAMR(r1);
            Assert.IsTrue(eve.ModoEmergenciaAMR03Activo);
            Assert.IsTrue(eve.PuedeOperarAMR03EnPista());
            Assert.IsFalse(r3.EnReservaBanca);
            Assert.IsNotEmpty(eve.MotivoEmergenciaAMR03);

            // B) Colapso <=3% BMS en AMR-01 + repliegue post-entrega sin soltar carga al recuperarse titular
            eve.ReiniciarTurnoCompleto();
            r1.transform.position = new Vector3(5f, 0.25886f, -20f);
            r1.estadoActual = RobotAMR.EstadoRobot.En_Transito;
            eve.EjecutarColapsoYRescateInmediato(r1);
            Assert.IsTrue(eve.ModoEmergenciaAMR03Activo);
            Assert.IsTrue(eve.PuedeOperarAMR03EnPista());
            Assert.IsFalse(r3.EnReservaBanca);

            r3.estadoActual = RobotAMR.EstadoRobot.Transportando;
            r1.estadoActual = RobotAMR.EstadoRobot.Inactivo;
            r1.bateriaActual = 80f;
            eve.ConfirmarReincorporacionAPista(r1);
            Assert.IsFalse(eve.ModoEmergenciaAMR03Activo);
            Assert.IsFalse(eve.PuedeOperarAMR03EnPista());
            Assert.IsTrue(r3.RetiroABancaPendientePostEntrega);
            Assert.IsTrue(r3.EnReservaBanca);
            Assert.AreEqual(RobotAMR.EstadoRobot.Transportando, r3.estadoActual);

            // Simular finalización de entrega y llegada a Pad_Inductivo_03
            r3.estadoActual = RobotAMR.EstadoRobot.Inactivo;
            r3.EnviarABancaReserva(eve.ObtenerPosicionPadPorUnidad(r3));
            Assert.IsTrue(r3.EnReservaBanca);
            Assert.IsFalse(r3.RetiroABancaPendientePostEntrega);

            // C) Relevo 24/7 (<20%) sin otro titular libre y sano -> autoriza AMR-03
            eve.ReiniciarTurnoCompleto();
            r2.estadoActual = RobotAMR.EstadoRobot.Transportando;
            r1.InducirInterrupcionPreventivaBateria(19.5f);
            eve.amrEnAlertaBateria20 = r1;
            eve.EjecutarRelevoFlota24_7();
            Assert.IsTrue(eve.ModoEmergenciaAMR03Activo);
            Assert.IsTrue(eve.PuedeOperarAMR03EnPista());
            Assert.IsFalse(r3.EnReservaBanca);

            // D) Retiro forzado en Escalón 6% -> autoriza AMR-03
            eve.ReiniciarTurnoCompleto();
            r1.bateriaActual = 5.5f;
            r1.estadoActual = RobotAMR.EstadoRobot.En_Transito;
            eve.ProcesarEscalonCritico6(r1);
            Assert.IsTrue(eve.ModoEmergenciaAMR03Activo);
            Assert.IsTrue(eve.PuedeOperarAMR03EnPista());
        }

        [Test]
        public void AMR03_NoCuentaEnActivosPisoCSV_CuandoEstaEnReservaExclusiva()
        {
            RobotManagerEVE prevEve = RobotManagerEVE.Instance;
            ModuloDespachoTMS prevTms = ModuloDespachoTMS.Instance;
            DashboardUI prevDash = DashboardUI.Instance;
            PropertyInfo propEve = typeof(RobotManagerEVE).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            PropertyInfo propTms = typeof(ModuloDespachoTMS).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            PropertyInfo propDash = typeof(DashboardUI).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);

            string tempDir = Path.Combine(Path.GetTempPath(), "SistemaLogistico_M22_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tempDir);

            try
            {
                DashboardUI dash = CrearObjetoTemporal("Test_UI_M22CSV").AddComponent<DashboardUI>();
                ModuloDespachoTMS tms = CrearObjetoTemporal("Test_TMS_M22CSV").AddComponent<ModuloDespachoTMS>();
                tms.ReiniciarEstadoMuelles();
                RobotManagerEVE eve = CrearEVE();
                ConfigurarFlotaTresAMRs(eve, out RobotAMR r1, out RobotAMR r2, out RobotAMR r3, "M22CSV");
                eve.gestorTMS = tms;

                propDash?.SetValue(null, dash);
                propTms?.SetValue(null, tms);
                propEve?.SetValue(null, eve);

                eve.IniciarTurno();
                r2.estadoActual = RobotAMR.EstadoRobot.FueraDeServicio_Danado;
                r2.tipoFallaActual = RobotAMR.TipoFallaAMR.FallaHardwareIrrecuperable;
                eve.flotaEscaladaDual = true; // Aun en modo dual, sin autorización de emergencia AMR-03 NO cuenta

                Assert.AreEqual(1, ExportadorTelemetriaCSV.ContarAMRsActivosEnPiso(eve));
                eve.GenerarNuevoRunId();
                ResultadoExportacionProductividad resBloq = ExportadorTelemetriaCSV.ExportarPaqueteProductividad(
                    out _,
                    motivoDisparo: "M22_RESERVA",
                    directorioBasePersonalizado: tempDir,
                    registrarEnHistorico: false,
                    notificarUI: false);

                ResumenCorridaJsonDTO dtoBloq = JsonUtility.FromJson<ResumenCorridaJsonDTO>(
                    File.ReadAllText(resBloq.RutaResumenJSON, new UTF8Encoding(true)));
                Assert.AreEqual(RobotManagerEVE.TasaNominalFisica1AMR, dtoBloq.tasa_teorica_flota_pal_h, 1e-2f);

                string[] lineasFlotaBloq = File.ReadAllLines(resBloq.RutaFlotaUnidadesCSV, new UTF8Encoding(true));
                string filaAmr03Bloq = Array.Find(lineasFlotaBloq, l => l.Contains(",AMR-03,"));
                Assert.IsNotNull(filaAmr03Bloq);
                Assert.AreEqual("TRUE", filaAmr03Bloq.Split(',')[4]);

                // Al autorizar emergencia real -> AMR-03 sí cuenta como activo en piso
                Assert.IsTrue(eve.AutorizarDespliegueEmergenciaAMR03("Falla HW AMR-02 (test CSV)"));
                Assert.AreEqual(2, ExportadorTelemetriaCSV.ContarAMRsActivosEnPiso(eve));

                eve.GenerarNuevoRunId();
                ResultadoExportacionProductividad resEmerg = ExportadorTelemetriaCSV.ExportarPaqueteProductividad(
                    out _,
                    motivoDisparo: "M22_EMERGENCIA",
                    directorioBasePersonalizado: tempDir,
                    registrarEnHistorico: false,
                    notificarUI: false);

                ResumenCorridaJsonDTO dtoEmerg = JsonUtility.FromJson<ResumenCorridaJsonDTO>(
                    File.ReadAllText(resEmerg.RutaResumenJSON, new UTF8Encoding(true)));
                Assert.AreEqual(RobotManagerEVE.TasaNominalFisica2AMRs, dtoEmerg.tasa_teorica_flota_pal_h, 1e-2f);

                string[] lineasFlotaEmerg = File.ReadAllLines(resEmerg.RutaFlotaUnidadesCSV, new UTF8Encoding(true));
                string filaAmr03Emerg = Array.Find(lineasFlotaEmerg, l => l.Contains(",AMR-03,"));
                Assert.IsNotNull(filaAmr03Emerg);
                Assert.AreEqual("FALSE", filaAmr03Emerg.Split(',')[4]);
            }
            finally
            {
                propEve?.SetValue(null, prevEve);
                propTms?.SetValue(null, prevTms);
                propDash?.SetValue(null, prevDash);
                if (Directory.Exists(tempDir))
                {
                    try { Directory.Delete(tempDir, recursive: true); } catch { }
                }
            }
        }

        [Test]
        public void BancaReservaSimetrica_NoSueltaCargaYBloqueaDespachoHastaReactivar()
        {
            RobotAMR r3 = CrearObjetoTemporal("AMR03_Banca").AddComponent<RobotAMR>();
            r3.idRobot = "AMR-03";
            r3.bateriaActual = 80f;
            r3.estadoActual = RobotAMR.EstadoRobot.Transportando;

            // Al programar retiro a banca durante una entrega en curso, no suelta la carga ni pasa a Inactivo prematuramente
            r3.ProgramarRetiroABancaPostEntrega(new Vector3(12f, 0f, -54f));
            Assert.IsTrue(r3.RetiroABancaPendientePostEntrega);
            Assert.IsTrue(r3.EnReservaBanca);
            Assert.AreEqual(RobotAMR.EstadoRobot.Transportando, r3.estadoActual);

            // Unidad en banca (Inactivo) rechaza nuevas asignaciones mientras esté en banca
            r3.estadoActual = RobotAMR.EstadoRobot.Inactivo;
            r3.EnviarABancaReserva(new Vector3(12f, 0f, -54f));
            Assert.IsTrue(r3.EnReservaBanca);
            Assert.IsFalse(r3.RetiroABancaPendientePostEntrega);
            GameObject rack = CrearObjetoTemporal("Rack_Banca_Test");
            r3.AsignarMision(new Pedido { id_pallet = "PAL-NO-BANCA", peso_kg = 1000f, coordenada_bodega = "P1-C1-F1" }, rack.transform, 0);
            Assert.AreEqual(RobotAMR.EstadoRobot.Inactivo, r3.estadoActual);

            // Reactivación simétrica habilita nuevamente la unidad para despacho
            r3.ReactivarDesdeBancaReserva();
            Assert.IsFalse(r3.EnReservaBanca);
            Assert.IsFalse(r3.RetornandoABanca);
        }

        [Test]
        public void MicroEsperaMenor5Segundos_NoDisparaAlerta78AlBuzon()
        {
            DashboardUI uiPrevia = DashboardUI.Instance;
            var propUi = typeof(DashboardUI).GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            var metodoPrivadoEval = typeof(RobotManagerEVE).GetMethod(
                "EvaluarEficienciaOperativaYEscalamiento",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance,
                null,
                new[] { typeof(Pedido), typeof(bool), typeof(bool) },
                null);
            Assert.IsNotNull(metodoPrivadoEval);

            try
            {
                DashboardUI ui = CrearObjetoTemporal("Test_UI_MicroEspera").AddComponent<DashboardUI>();
                propUi?.SetValue(null, ui);

                RobotManagerEVE eve = CrearEVE();
                RelojSimuladorTurno.EstablecerHoraSimuladorInterno(1.0f);
                eve.turnoIniciado = true;
                eve.ReiniciarContadoresIncidentesTurno();
                eve.flotaEscaladaDual = true;
                eve.palletsEnColaWMS = 20;

                RobotAMR r1 = CrearObjetoTemporal("AMR01_ME").AddComponent<RobotAMR>();
                r1.idRobot = "AMR-01";
                r1.bateriaActual = 80f;
                r1.estadoActual = RobotAMR.EstadoRobot.Transportando;

                RobotAMR r2 = CrearObjetoTemporal("AMR02_ME").AddComponent<RobotAMR>();
                r2.idRobot = "AMR-02";
                r2.bateriaActual = 80f;
                r2.estadoActual = RobotAMR.EstadoRobot.Interrumpido; // simula parada transitoria < 5s

                eve.robotAMR_01 = r1;
                eve.robotAMR_02 = r2;

                // En micro-esperas (< 5s), r2 aún conserva eficiencia alta vía EWMA y el buzón NO recibe falsas alarmas < 78%
                for (int i = 0; i < 3; i++)
                {
                    metodoPrivadoEval.Invoke(eve, new object[] { null, false, true });
                }

                Assert.AreEqual(0, ui.HistorialFeedbackSupervisor.Count, "Una micro-espera < 5s o caída no sostenida (< 6s) no debe disparar alerta al Buzón.");

                // Diagnóstico explícito de causa operativa cuando existe espera sostenida (> 5s)
                string motivoConEspera = RobotManagerEVE.ConstruirMotivoCaidaEficienciaDual(
                    1000f, 80f, false, 1000f, 80f, false, 20, 7.0f, blq1: false, blq2: true);
                StringAssert.Contains("espera operativa sostenida", motivoConEspera);
                StringAssert.DoesNotContain("alta presión de cola", motivoConEspera);
            }
            finally
            {
                propUi?.SetValue(null, uiPrevia);
            }
        }

        [Test]
        public void PredictibilidadSLA_IndependienteDeEficienciaOperativa_CalculaViableAjustadoYRiesgo()
        {
            RobotManagerEVE eve = CrearEVE();
            RobotAMR r1 = CrearObjetoTemporal("AMR01_Pred").AddComponent<RobotAMR>();
            r1.idRobot = "AMR-01";
            r1.bateriaActual = 80f;
            r1.estadoActual = RobotAMR.EstadoRobot.Inactivo;
            eve.robotAMR_01 = r1;

            eve.IniciarTurno();
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(7.0f); // Resta 1.00h exacto, tasa nominal física 1 AMR = 16.2 pal/h

            // 1) Standby (0 pallets)
            eve.palletsEnColaWMS = 0;
            eve.EvaluarEficienciaOperativaYEscalamiento(null, permitirDespachoInmediato: false);
            Assert.AreEqual(RobotManagerEVE.EstadoPredictibilidadSLA.Standby, eve.PredictibilidadSLATurno);
            Assert.AreEqual("STANDBY • 0 PAL", eve.ResumenPredictibilidadSLACorto);

            // 2) Viable (8 pallets / 16.2 pal/h = 0.4938h <= 0.85h) mientras eficiencia operativa = 100%
            eve.palletsEnColaWMS = 8;
            eve.EvaluarEficienciaOperativaYEscalamiento(null, permitirDespachoInmediato: false);
            Assert.AreEqual(100.0f, eve.EficienciaOperativaFlotaActiva, 1e-2f);
            Assert.AreEqual(RobotManagerEVE.TasaNominalFisica1AMR, eve.TasaRealFlotaPalHora, 1e-2f);
            Assert.AreEqual(8f / RobotManagerEVE.TasaNominalFisica1AMR, eve.ETAColaTurnoHoras, 1e-2f);
            Assert.AreEqual(RobotManagerEVE.EstadoPredictibilidadSLA.Viable, eve.PredictibilidadSLATurno);
            StringAssert.Contains("SLA OK", eve.ResumenPredictibilidadSLACorto);

            // 3) Ajustado (15 pallets / 16.2 pal/h = 0.9259h en (0.85h..1.00h]) mientras eficiencia operativa sigue en 100%
            eve.palletsEnColaWMS = 15;
            eve.EvaluarEficienciaOperativaYEscalamiento(null, permitirDespachoInmediato: false);
            Assert.AreEqual(100.0f, eve.EficienciaOperativaFlotaActiva, 1e-2f);
            Assert.AreEqual(RobotManagerEVE.EstadoPredictibilidadSLA.Ajustado, eve.PredictibilidadSLATurno);
            StringAssert.Contains("AJUST.", eve.ResumenPredictibilidadSLACorto);

            // 4) En Riesgo (20 pallets / 16.2 pal/h = 1.2346h > 1.00h) con eficiencia operativa intacta en 100%
            eve.palletsEnColaWMS = 20;
            eve.EvaluarEficienciaOperativaYEscalamiento(null, permitirDespachoInmediato: false);
            Assert.AreEqual(100.0f, eve.EficienciaOperativaFlotaActiva, 1e-2f);
            Assert.AreEqual(RobotManagerEVE.EstadoPredictibilidadSLA.EnRiesgo, eve.PredictibilidadSLATurno);
            Assert.Less(eve.MargenSLATurnoHoras, 0f);
            StringAssert.Contains("RIESGO", eve.ResumenPredictibilidadSLACorto);
        }

        [Test]
        public void ETA_ContinuoYBayesiano_DescuentaEnTiempoRealYConvergeConMuestrasEmpiricas()
        {
            RobotManagerEVE eve = CrearEVE();
            RobotAMR r1 = CrearObjetoTemporal("AMR01_Bayes").AddComponent<RobotAMR>();
            r1.idRobot = "AMR-01";
            r1.bateriaActual = 80f;
            r1.estadoActual = RobotAMR.EstadoRobot.Inactivo;
            eve.robotAMR_01 = r1;

            GameObject goMuelle = CrearObjetoTemporal("Muelle_Test_ETA");
            goMuelle.transform.position = new Vector3(37.03f, 1.75f, 4.05f);
            r1.zonaTransferencia = goMuelle.transform;

            eve.IniciarTurno();
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(0.0f);
            eve.palletsEnColaWMS = 30;
            eve.flotaEscaladaDual = false;

            // 1) ETA inicial de 30 pallets con 0 muestras empíricas -> 30 / 16.2 = 1.8519h (~01:52)
            eve.ActualizarPredictibilidadSLATurno();
            Assert.AreEqual(RobotManagerEVE.TasaNominalFisica1AMR, eve.TasaRealFlotaPalHora, 1e-2f);
            Assert.AreEqual(30f / RobotManagerEVE.TasaNominalFisica1AMR, eve.ETAColaTurnoHoras, 1e-3f);
            Assert.AreEqual("01:52", RobotManagerEVE.FormatearDuracionHM(eve.ETAColaTurnoHoras));

            // 2) Mezcla bayesiana (m=3) tras 3 ciclos empíricos de 240s sin doble división por eficiencia
            r1.MetricasTurno.RegistrarEntrega(1000f, 240.0f);
            r1.MetricasTurno.RegistrarEntrega(1000f, 240.0f);
            r1.MetricasTurno.RegistrarEntrega(1000f, 240.0f);

            float tCicloEff = eve.CalcularTiempoCicloEfectivoSeg(out int muestras);
            float tCicloEsperado = ((3.0f * (3600.0f / RobotManagerEVE.TasaNominalFisica1AMR)) + (3.0f * 240.0f)) / 6.0f;
            Assert.AreEqual(3, muestras);
            Assert.AreEqual(tCicloEsperado, tCicloEff, 1e-2f);

            eve.ActualizarPredictibilidadSLATurno();
            Assert.AreEqual(3600.0f / tCicloEsperado, eve.TasaRealFlotaPalHora, 1e-2f);

            // 3) Descuento continuo segundo a segundo durante tramo Transportando en vuelo
            r1.estadoActual = RobotAMR.EstadoRobot.Transportando;
            r1.transform.position = new Vector3(37.03f, 0.25f, -34.0f);
            eve.ActualizarPredictibilidadSLATurno();
            float etaLejos = eve.ETAColaTurnoHoras;

            r1.transform.position = new Vector3(37.03f, 0.25f, -15.5f);
            eve.ActualizarPredictibilidadSLATurno();
            float etaCerca = eve.ETAColaTurnoHoras;

            Assert.Less(etaCerca, etaLejos);
        }

        [Test]
        public void TasasUnificadasYCicloReferencia_ConvergenEnNucleoUnico()
        {
            Assert.AreEqual(16.2f, ModeloCicloETA.TasaNominalFisica1AMR, 1e-4f);
            Assert.AreEqual(ModeloCicloETA.TasaNominalFisica1AMR, RobotManagerEVE.TasaNominalPalletHora1AMR, 1e-4f);
            Assert.AreEqual(ModeloCicloETA.TasaNominalFisica1AMR, RobotManagerEVE.TasaNominalFisica1AMR, 1e-4f);
            Assert.AreEqual(32.4f, RobotManagerEVE.TasaNominalFisica2AMRs, 1e-4f);

            float tCicloBase = RobotManagerEVE.CalcularTiempoCicloReferenciaSeg(Pedido.PesoReferenciaBaseKg);
            Assert.GreaterOrEqual(tCicloBase, 218.0f);
            Assert.LessOrEqual(tCicloBase, 224.0f);
        }

        private GameObject CrearObjetoTemporal(string nombre)
        {
            GameObject go = new GameObject(nombre);
            objetosTemporales.Add(go);
            return go;
        }
    }
}
