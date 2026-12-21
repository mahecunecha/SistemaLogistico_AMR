using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace ProyectoBodega.Tests.EditMode
{
    public class ProductividadReportesTests
    {
        private readonly List<GameObject> objetosTemporales = new List<GameObject>();
        private string directorioTempTests;

        private RobotManagerEVE prevEve;
        private ModuloDespachoTMS prevTms;
        private DashboardUI prevDash;

        private static void SetSingleton<T>(T valor) where T : UnityEngine.Object
        {
            PropertyInfo prop = typeof(T).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            if (prop != null && prop.CanWrite)
            {
                prop.SetValue(null, valor);
                return;
            }
            FieldInfo backing = typeof(T).GetField("<Instance>k__BackingField", BindingFlags.NonPublic | BindingFlags.Static);
            if (backing != null)
            {
                backing.SetValue(null, valor);
            }
        }

        [SetUp]
        public void SetUp()
        {
            prevEve = RobotManagerEVE.Instance;
            prevTms = ModuloDespachoTMS.Instance;
            prevDash = DashboardUI.Instance;

            directorioTempTests = Path.Combine(
                Path.GetTempPath(),
                "SistemaLogistico_AMR_Tests_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(directorioTempTests);
        }

        [TearDown]
        public void TearDown()
        {
            RelojSimuladorTurno.ReiniciarRelojTurno(0.0f);

            SetSingleton(prevEve);
            SetSingleton(prevTms);
            SetSingleton(prevDash);

            for (int i = objetosTemporales.Count - 1; i >= 0; i--)
            {
                if (objetosTemporales[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(objetosTemporales[i]);
                }
            }
            objetosTemporales.Clear();

            if (!string.IsNullOrEmpty(directorioTempTests) && Directory.Exists(directorioTempTests))
            {
                try
                {
                    Directory.Delete(directorioTempTests, recursive: true);
                }
                catch
                {
                    // Limpieza best-effort en entorno Windows/Linux
                }
            }
        }

        private RobotManagerEVE CrearEVE(out ModuloDespachoTMS tms, out DashboardUI dash, out RobotAMR amr01)
        {
            GameObject goTms = new GameObject("Test_ModuloDespachoTMS_Rep");
            objetosTemporales.Add(goTms);
            tms = goTms.AddComponent<ModuloDespachoTMS>();
            tms.ReiniciarEstadoMuelles();
            SetSingleton(tms);

            GameObject goDash = new GameObject("Test_DashboardUI_Rep");
            objetosTemporales.Add(goDash);
            dash = goDash.AddComponent<DashboardUI>();
            SetSingleton(dash);

            GameObject goAmr = new GameObject("Test_AMR01_Rep");
            objetosTemporales.Add(goAmr);
            amr01 = goAmr.AddComponent<RobotAMR>();
            amr01.idRobot = "AMR-01";
            amr01.bateriaActual = 74.5f;
            amr01.MetricasTurno.Reiniciar(80.0f);

            GameObject goEve = new GameObject("Test_RobotManagerEVE_Rep");
            objetosTemporales.Add(goEve);
            RobotManagerEVE eve = goEve.AddComponent<RobotManagerEVE>();
            eve.robotAMR_01 = amr01;
            eve.gestorTMS = tms;
            SetSingleton(eve);

            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(2.5f);
            return eve;
        }

        private static Manifiesto CrearManifiestoLote(string idLote, int totalPallets)
        {
            return new Manifiesto
            {
                tipo_contrato = Manifiesto.ContratoPlantilla,
                id_lote = idLote,
                total_pallets = totalPallets,
                peso_total_kg = totalPallets * 950f,
                pedidos = new List<Pedido>
                {
                    new Pedido
                    {
                        id_pallet = $"PAL-{idLote}-01",
                        nombre_producto = "Cerveza Barril",
                        codigo_sku = "SKU-BAR-950",
                        peso_kg = 950f,
                        coordenada_bodega = "E3-N1-A01"
                    }
                }
            };
        }

        private static List<List<string>> ParsearCSV(string ruta)
        {
            string contenido = File.ReadAllText(ruta, new UTF8Encoding(true));
            var filas = new List<List<string>>();
            var filaActual = new List<string>();
            var campo = new StringBuilder();
            bool enComillas = false;

            for (int i = 0; i < contenido.Length; i++)
            {
                char c = contenido[i];
                if (enComillas)
                {
                    if (c == '"')
                    {
                        if (i + 1 < contenido.Length && contenido[i + 1] == '"')
                        {
                            campo.Append('"');
                            i++;
                        }
                        else
                        {
                            enComillas = false;
                        }
                    }
                    else
                    {
                        campo.Append(c);
                    }
                }
                else
                {
                    if (c == '"')
                    {
                        enComillas = true;
                    }
                    else if (c == ',')
                    {
                        filaActual.Add(campo.ToString());
                        campo.Clear();
                    }
                    else if (c == '\r')
                    {
                        if (i + 1 < contenido.Length && contenido[i + 1] == '\n') i++;
                        filaActual.Add(campo.ToString());
                        campo.Clear();
                        if (filaActual.Count > 1 || (filaActual.Count == 1 && !string.IsNullOrEmpty(filaActual[0])))
                        {
                            filas.Add(filaActual);
                        }
                        filaActual = new List<string>();
                    }
                    else if (c == '\n')
                    {
                        filaActual.Add(campo.ToString());
                        campo.Clear();
                        if (filaActual.Count > 1 || (filaActual.Count == 1 && !string.IsNullOrEmpty(filaActual[0])))
                        {
                            filas.Add(filaActual);
                        }
                        filaActual = new List<string>();
                    }
                    else
                    {
                        campo.Append(c);
                    }
                }
            }

            if (campo.Length > 0 || filaActual.Count > 0)
            {
                filaActual.Add(campo.ToString());
                filas.Add(filaActual);
            }

            return filas;
        }

        private static void AssertTieneBomUtf8YColumnasConsistentes(string ruta, int minimoFilas)
        {
            Assert.IsTrue(File.Exists(ruta), $"Archivo esperado inexistente: {ruta}");
            byte[] bytes = File.ReadAllBytes(ruta);
            Assert.GreaterOrEqual(bytes.Length, 3, $"Archivo vacío: {ruta}");
            Assert.AreEqual(0xEF, bytes[0], $"Falta byte BOM[0] en {ruta}");
            Assert.AreEqual(0xBB, bytes[1], $"Falta byte BOM[1] en {ruta}");
            Assert.AreEqual(0xBF, bytes[2], $"Falta byte BOM[2] en {ruta}");

            List<List<string>> filas = ParsearCSV(ruta);
            Assert.GreaterOrEqual(filas.Count, minimoFilas, $"Filas insuficientes en {ruta}");
            int columnasCabecera = filas[0].Count;
            Assert.Greater(columnasCabecera, 1, $"Cabecera inválida en {ruta}");

            for (int r = 1; r < filas.Count; r++)
            {
                Assert.AreEqual(
                    columnasCabecera,
                    filas[r].Count,
                    $"Inconsistencia de columnas en {Path.GetFileName(ruta)} fila {r + 1}");
            }
        }

        [Test]
        public void ExportarPaqueteProductividad_GeneraTodosLosArchivosConBOMJsonValidoYColumnasConsistentes()
        {
            RobotManagerEVE eve = CrearEVE(out ModuloDespachoTMS tms, out DashboardUI dash, out RobotAMR amr01);
            eve.GenerarNuevoRunId();
            eve.palletsCompletadosTurno = 1;

            amr01.MetricasTurno.RegistrarEntrega(1050f, 34.2f);
            amr01.MetricasTurno.DistanciaVacioM = 40.5f;
            amr01.MetricasTurno.DistanciaCargadoM = 45.0f;
            amr01.MetricasTurno.TiempoProductivoSeg = 30.0f;

            var pedidoTest = new Pedido
            {
                id_pallet = "PAL-TEST-101",
                nombre_producto = "Aguila Original",
                codigo_sku = "SKU-AG-101",
                peso_kg = 1050f,
                coordenada_bodega = "E3-N2-B02"
            };
            tms.RegistrarEstibaEnCamion(
                1,
                pedidoTest,
                null,
                slotAsignado: 1,
                idRobot: "AMR-01",
                idLote: "LOTE-TEST-01",
                horaDespachoTurno: "20:15:00",
                tiempoCicloRealSeg: 34.2f,
                tiempoEsperaCicloSeg: 1.5f,
                bateriaAlEntregarPct: 74.5f,
                eficienciaAlEntregarPct: 97.5f);

            dash.RegistrarLog("[WMS]: Despacho de prueba completado.");

            ResultadoExportacionProductividad res = ExportadorTelemetriaCSV.ExportarPaqueteProductividad(
                out int totalFilas,
                motivoDisparo: "TEST_COMPLETO",
                directorioBasePersonalizado: directorioTempTests,
                registrarEnHistorico: true,
                notificarUI: false);

            Assert.Greater(totalFilas, 0);
            AssertTieneBomUtf8YColumnasConsistentes(res.RutaResumenTurnoCSV, 2);
            AssertTieneBomUtf8YColumnasConsistentes(res.RutaFlotaUnidadesCSV, 2);
            AssertTieneBomUtf8YColumnasConsistentes(res.RutaDetalleCiclosCSV, 2);
            AssertTieneBomUtf8YColumnasConsistentes(res.RutaEventosBuzonCSV, 2);
            AssertTieneBomUtf8YColumnasConsistentes(res.RutaHistoricoTurnosCSV, 2);

            Assert.IsTrue(File.Exists(res.RutaResumenJSON));
            string jsonTexto = File.ReadAllText(res.RutaResumenJSON, new UTF8Encoding(true));
            ResumenCorridaJsonDTO dto = JsonUtility.FromJson<ResumenCorridaJsonDTO>(jsonTexto);
            Assert.IsNotNull(dto);
            Assert.AreEqual(eve.RunIdActual, dto.run_id);
            Assert.AreEqual(1, dto.pallets_entregados);
            Assert.AreEqual(1f / 2.5f, dto.throughput_real_pal_h, 1e-2f);
            Assert.AreEqual(RobotManagerEVE.TasaNominalFisica1AMR, dto.tasa_teorica_flota_pal_h, 1e-2f);
            Assert.AreEqual(1, dto.unidades.Count);
            Assert.AreEqual(3, dto.muelles.Count);

            string detalleTexto = File.ReadAllText(res.RutaDetalleCiclosCSV, new UTF8Encoding(true));
            StringAssert.Contains("AMR-01", detalleTexto);
            StringAssert.Contains("E3", detalleTexto);
        }

        [Test]
        public void IngestaMultiplesLotes_NoSobrescribeContadoresAdmitidosYRechazados()
        {
            RobotManagerEVE eve = CrearEVE(out _, out _, out _);
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(2.0f); // 6.0h restantes -> 1 AMR = 97.2 pal >= 90 pal, 2 AMRs = 194.4 pal < 540 pal
            eve.GenerarNuevoRunId();

            eve.EvaluarIngestaAutonoma(CrearManifiestoLote("LOTE-A", 30));
            eve.EvaluarIngestaAutonoma(CrearManifiestoLote("LOTE-B", 60));
            eve.EvaluarIngestaAutonoma(CrearManifiestoLote("LOTE-C", 450));

            Assert.AreEqual(2, eve.TotalLotesAdmitidosTurno);
            Assert.AreEqual(1, eve.TotalLotesRechazadosTurno);
            Assert.AreEqual(90, eve.TotalPalletsAdmitidosTurno);
            Assert.AreEqual(450, eve.TotalPalletsRechazadosTurno);
            Assert.AreEqual(3, eve.HistorialLotesTurno.Count);
        }

        [Test]
        public void BitacoraSinTruncamiento120_ExportaMasDe150EventosYAlertasBuzon()
        {
            RobotManagerEVE eve = CrearEVE(out _, out DashboardUI dash, out _);
            eve.GenerarNuevoRunId();

            for (int i = 1; i <= 140; i++)
            {
                dash.RegistrarLog($"[TMS - EVENTO #{i}]: Registro normal, con \"comillas\" y coma en bitácora.");
            }
            for (int i = 1; i <= 20; i++)
            {
                dash.RegistrarFeedbackSupervisor($"[BMS - ALERTA #{i}]: Revisión Buzón AMR-01, \"LiFePO4\" estable.");
            }

            ResultadoExportacionProductividad res = ExportadorTelemetriaCSV.ExportarPaqueteProductividad(
                out _,
                motivoDisparo: "TEST_BITACORA",
                directorioBasePersonalizado: directorioTempTests,
                registrarEnHistorico: false,
                notificarUI: false);

            AssertTieneBomUtf8YColumnasConsistentes(res.RutaEventosBuzonCSV, 161);
            List<List<string>> filasEventos = ParsearCSV(res.RutaEventosBuzonCSV);
            Assert.GreaterOrEqual(filasEventos.Count - 1, 160);

            int conteoBuzon = 0;
            for (int r = 1; r < filasEventos.Count; r++)
            {
                Assert.AreEqual(8, filasEventos[r].Count, $"Fila {r} sin 8 columnas exactas RFC 4180");
                if (filasEventos[r][3] == "BUZON_SUPERVISOR")
                {
                    conteoBuzon++;
                }
            }
            Assert.AreEqual(20, conteoBuzon);

            ResumenCorridaJsonDTO dto = JsonUtility.FromJson<ResumenCorridaJsonDTO>(
                File.ReadAllText(res.RutaResumenJSON, new UTF8Encoding(true)));
            Assert.AreEqual(20, dto.alertas_buzon_total);
        }

        [Test]
        public void HistoricoTurnos_AcumulaFilasPorCorridaYBloqueaRutasDentroDeAssets()
        {
            RobotManagerEVE eve = CrearEVE(out _, out _, out _);

            eve.GenerarNuevoRunId();
            ExportadorTelemetriaCSV.ExportarPaqueteProductividad(
                out _,
                motivoDisparo: "CORRIDA_1",
                directorioBasePersonalizado: directorioTempTests,
                registrarEnHistorico: true,
                notificarUI: false);

            eve.GenerarNuevoRunId();
            ResultadoExportacionProductividad res2 = ExportadorTelemetriaCSV.ExportarPaqueteProductividad(
                out _,
                motivoDisparo: "CORRIDA_2",
                directorioBasePersonalizado: directorioTempTests,
                registrarEnHistorico: true,
                notificarUI: false);

            AssertTieneBomUtf8YColumnasConsistentes(res2.RutaHistoricoTurnosCSV, 3);
            List<List<string>> filasHist = ParsearCSV(res2.RutaHistoricoTurnosCSV);
            Assert.AreEqual(3, filasHist.Count, "historico_turnos.csv debe contener exactamente 1 cabecera + 2 corridas");

            string rutaIlegal = Path.Combine(Application.dataPath, "ReportesIlegales");
            string rutaResuelta = ExportadorTelemetriaCSV.ResolverDirectorioBaseReportes(rutaIlegal);
            string esperadaDefecto = Path.Combine(Application.persistentDataPath, "Reportes_SCADA");
            Assert.AreEqual(Path.GetFullPath(esperadaDefecto), Path.GetFullPath(rutaResuelta));
        }

        [Test]
        public void ExportarPaqueteProductividad_BalanceInventarioConMermaYIdPalletStock_Mantiene8ColsEnEventos()
        {
            RobotManagerEVE eve = CrearEVE(out ModuloDespachoTMS tms, out _, out _);
            eve.GenerarNuevoRunId();

            GameObject slot1 = new GameObject("E1-P1-C1-F1");
            GameObject slot2 = new GameObject("E3-P1-C1-F1");
            GameObject slot3 = new GameObject("E4-P1-C1-F1");
            objetosTemporales.Add(slot1);
            objetosTemporales.Add(slot2);
            objetosTemporales.Add(slot3);

            eve.RegistrarInventarioLogico(new[]
            {
                ("E1-P1-C1-F1", "E1", slot1.transform, (Transform)null),
                ("E3-P1-C1-F1", "E3", slot2.transform, (Transform)null),
                ("E4-P1-C1-F1", "E4", slot3.transform, (Transform)null)
            });

            Assert.IsTrue(eve.TryObtenerRegistroSlot("E1-P1-C1-F1", out var r1));
            Assert.IsTrue(eve.TryObtenerRegistroSlot("E3-P1-C1-F1", out var r2));

            Pedido pEnt = new Pedido { id_pallet = "ORD-1", id_pallet_stock = r1.IdPalletStock, peso_kg = r1.PesoRealKg, coordenada_bodega = r1.Coordenada, codigo_sku = r1.CodigoSKU, nombre_producto = r1.NombreProducto };
            Pedido pMer = new Pedido { id_pallet = "ORD-2", id_pallet_stock = r2.IdPalletStock, peso_kg = r2.PesoRealKg, coordenada_bodega = r2.Coordenada, codigo_sku = r2.CodigoSKU, nombre_producto = r2.NombreProducto };

            eve.NotificarSlotExtraidoEnTransito(pEnt);
            tms.RegistrarEstibaEnCamion(1, pEnt, null, slotAsignado: 1, idRobot: "AMR-01");
            eve.ConfirmarDescuentoSlotEntregado(pEnt);
            eve.NotificarSlotExtraidoEnTransito(pMer);
            Assert.IsTrue(eve.RegistrarSlotComoMerma(pMer, "Dano en descarga muelle"));

            ResultadoExportacionProductividad res = ExportadorTelemetriaCSV.ExportarPaqueteProductividad(
                out _,
                motivoDisparo: "TEST_BALANCE_MERMA",
                directorioBasePersonalizado: directorioTempTests,
                registrarEnHistorico: true,
                notificarUI: false);

            ResumenCorridaJsonDTO dto = JsonUtility.FromJson<ResumenCorridaJsonDTO>(
                File.ReadAllText(res.RutaResumenJSON, new UTF8Encoding(true)));
            Assert.AreEqual(3, dto.stock_inicial);
            Assert.AreEqual(1, dto.stock_restante);
            Assert.AreEqual(1, dto.stock_en_rack);
            Assert.AreEqual(0, dto.stock_reservado);
            Assert.AreEqual(0, dto.stock_en_transito);
            Assert.AreEqual(1, dto.stock_entregado);
            Assert.AreEqual(1, dto.stock_merma);
            Assert.IsTrue(dto.balance_inventario_ok);

            List<List<string>> filasDetalle = ParsearCSV(res.RutaDetalleCiclosCSV);
            Assert.AreEqual("id_pallet_stock", filasDetalle[0][filasDetalle[0].Count - 1]);
            Assert.AreEqual(r1.IdPalletStock, filasDetalle[1][filasDetalle[1].Count - 1]);

            List<List<string>> filasEventos = ParsearCSV(res.RutaEventosBuzonCSV);
            Assert.AreEqual(8, filasEventos[0].Count, "eventos_y_buzon.csv debe conservar exactamente 8 columnas.");
        }

        [Test]
        public void ExportarPaqueteProductividad_CoherenciaEnergiaWhYRelojTurno_Conserva8ColsEnEventos()
        {
            RobotManagerEVE eve = CrearEVE(out _, out _, out RobotAMR amr01);
            eve.GenerarNuevoRunId();

            const float deltaSoC = 5.5f;
            float energiaWh = ModeloEnergiaKMP1500.ConvertirPorcentajeSoCAWh(deltaSoC);
            amr01.bateriaActual = 80.0f - deltaSoC;
            amr01.MetricasTurno.EnergiaConsumidaWh = energiaWh;

            double inicioSeg = RelojSimuladorTurno.SegundosTranscurridos;
            RelojSimuladorTurno.AvanzarTickSimulador(220.0);
            float duracionMedida = (float)(RelojSimuladorTurno.SegundosTranscurridos - inicioSeg);
            amr01.MetricasTurno.RegistrarEntrega(1000f, duracionMedida);

            ResultadoExportacionProductividad res = ExportadorTelemetriaCSV.ExportarPaqueteProductividad(
                out _,
                motivoDisparo: "TEST_M21_ENERGIA",
                directorioBasePersonalizado: directorioTempTests,
                registrarEnHistorico: false,
                notificarUI: false);

            ResumenCorridaJsonDTO dto = JsonUtility.FromJson<ResumenCorridaJsonDTO>(
                File.ReadAllText(res.RutaResumenJSON, new UTF8Encoding(true)));
            Assert.AreEqual(deltaSoC * 60.0f, dto.energia_consumida_total_wh, 1e-2f);
            Assert.AreEqual(220.0f, dto.tiempo_ciclo_prom_seg, 1e-2f);

            List<List<string>> filasEventos = ParsearCSV(res.RutaEventosBuzonCSV);
            Assert.AreEqual(8, filasEventos[0].Count);
        }
    }
}
