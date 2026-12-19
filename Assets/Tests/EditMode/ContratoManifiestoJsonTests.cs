using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace ProyectoBodega.Tests.EditMode
{
    public class ContratoManifiestoJsonTests
    {
        [Test]
        public void TryParsearYValidarManifiesto_ContratosStreamingAssets_DeserializaCamposCompletos()
        {
            string rutaBase = Path.Combine(Application.streamingAssetsPath, "manifiesto.json");
            Assert.IsTrue(File.Exists(rutaBase), "Falta manifiesto.json en StreamingAssets.");

            bool okBase = RobotManagerEVE.TryParsearYValidarManifiesto(
                File.ReadAllText(rutaBase),
                null,
                out Manifiesto baseJson,
                out string errBase);

            Assert.IsTrue(okBase, errBase);
            Assert.IsNotNull(baseJson);
            Assert.IsNotNull(baseJson.pedidos);
            Assert.AreEqual(3, baseJson.pedidos.Count);
            Assert.AreEqual("PAL-8491", baseJson.pedidos[0].id_pallet);
            Assert.AreEqual("AGU-RUB-330", baseJson.pedidos[0].codigo_sku);
            Assert.AreEqual(850f, baseJson.pedidos[0].peso_kg, 1e-3f);
            Assert.AreEqual("P1-C1-F1", baseJson.pedidos[0].coordenada_bodega);
            Assert.AreEqual("PAL-8493", baseJson.pedidos[2].id_pallet);
            Assert.AreEqual(920f, baseJson.pedidos[2].peso_kg, 1e-3f);

            var lotesEsperados = new[]
            {
                (archivo: "Bandeja_ERP/01_Operativos/lote_08_explicito_1a1.json", idLote: "LOTE-OP-EXP-008", tipo: Manifiesto.ContratoExplicito, totalPallets: 8, pedidosCount: 8),
                (archivo: "Bandeja_ERP/01_Operativos/lote_30_pallets.json", idLote: "LOTE-ERP-030", tipo: Manifiesto.ContratoPlantilla, totalPallets: 30, pedidosCount: 8),
                (archivo: "Bandeja_ERP/01_Operativos/lote_120_pallets_dual.json", idLote: "LOTE-ERP-120-DUAL", tipo: Manifiesto.ContratoPlantilla, totalPallets: 120, pedidosCount: 8),
                (archivo: "Bandeja_ERP/02_Pruebas_Filtros/lote_pesado_2amr_alerta78.json", idLote: "LOTE-ERP-060-PESADO-78", tipo: Manifiesto.ContratoPlantilla, totalPallets: 60, pedidosCount: 8),
                (archivo: "Bandeja_ERP/02_Pruebas_Filtros/lote_260_rechazo_sla.json", idLote: "LOTE-ERP-260", tipo: Manifiesto.ContratoPlantilla, totalPallets: 260, pedidosCount: 8),
                (archivo: "Bandeja_ERP/02_Pruebas_Filtros/lote_450_rechazo_sla.json", idLote: "LOTE-ERP-450", tipo: Manifiesto.ContratoPlantilla, totalPallets: 450, pedidosCount: 8),
                (archivo: "Bandeja_ERP/02_Pruebas_Filtros/lote_360_rechazo_exceso_stock.json", idLote: "LOTE-ERP-360-EXCESO", tipo: Manifiesto.ContratoPlantilla, totalPallets: 360, pedidosCount: 3),
                (archivo: "Bandeja_ERP/02_Pruebas_Filtros/lote_rechazo_coordenada_inexistente.json", idLote: "LOTE-ERP-RECHAZO-COORD", tipo: Manifiesto.ContratoExplicito, totalPallets: 4, pedidosCount: 4)
            };

            for (int i = 0; i < lotesEsperados.Length; i++)
            {
                var esperado = lotesEsperados[i];
                string rutaLote = Path.Combine(Application.streamingAssetsPath, esperado.archivo);
                Assert.IsTrue(File.Exists(rutaLote), $"Falta {esperado.archivo} en StreamingAssets.");

                bool ok = RobotManagerEVE.TryParsearYValidarManifiesto(
                    File.ReadAllText(rutaLote),
                    null,
                    out Manifiesto lote,
                    out string err);

                Assert.IsTrue(ok, $"{esperado.archivo}: {err}");
                Assert.AreEqual(esperado.idLote, lote.id_lote);
                Assert.AreEqual(esperado.tipo, lote.tipo_contrato);
                Assert.AreEqual(esperado.totalPallets, lote.total_pallets);
                Assert.AreEqual(esperado.pedidosCount, lote.pedidos.Count);
            }

            // El archivo de rechazo por peso inválido debe ser rechazado por TryParsearYValidarManifiesto (sin Clamp silencioso)
            string rutaPesoInvalido = Path.Combine(Application.streamingAssetsPath, "Bandeja_ERP/02_Pruebas_Filtros/lote_rechazo_peso_invalido.json");
            Assert.IsTrue(File.Exists(rutaPesoInvalido));
            bool okPesoInvalido = RobotManagerEVE.TryParsearYValidarManifiesto(
                File.ReadAllText(rutaPesoInvalido),
                null,
                out _,
                out string errPesoInvalido);
            Assert.IsFalse(okPesoInvalido);
            StringAssert.Contains("850", errPesoInvalido);
            StringAssert.Contains("1250", errPesoInvalido);
        }

        [Test]
        public void TryParsearYValidarManifiesto_LotePlantillaSinPedidos_RequiereFallbackOUsarPesoInventario()
        {
            const string jsonSoloTotal = "{\"tipo_contrato\":\"PLANTILLA\",\"id_lote\":\"LOTE-HYB\",\"total_pallets\":15,\"pedidos\":[]}";

            bool sinFallback = RobotManagerEVE.TryParsearYValidarManifiesto(
                jsonSoloTotal,
                null,
                out _,
                out string errSinFallback);

            Assert.IsFalse(sinFallback);
            Assert.AreEqual("Esquema inválido", errSinFallback);

            var fallback = new List<Pedido>
            {
                new Pedido
                {
                    id_pallet = "PAL-FB-01",
                    nombre_producto = "Producto Fallback",
                    codigo_sku = "SKU-FB",
                    peso_kg = 850f,
                    coordenada_bodega = "P1-C1-F1"
                }
            };

            bool conFallback = RobotManagerEVE.TryParsearYValidarManifiesto(
                jsonSoloTotal,
                fallback,
                out Manifiesto loteConFallback,
                out string errConFallback);

            Assert.IsTrue(conFallback, errConFallback);
            Assert.IsNotNull(loteConFallback);
            Assert.AreEqual(1, loteConFallback.pedidos.Count);
            Assert.AreEqual("PAL-FB-01", loteConFallback.pedidos[0].id_pallet);

            const string jsonConInventario = "{\"tipo_contrato\":\"PLANTILLA\",\"id_lote\":\"LOTE-INV\",\"total_pallets\":12,\"usar_peso_inventario\":true,\"pedidos\":[]}";
            bool okInv = RobotManagerEVE.TryParsearYValidarManifiesto(jsonConInventario, null, out Manifiesto loteInv, out string errInv);
            Assert.IsTrue(okInv, errInv);
            Assert.IsTrue(loteInv.usar_peso_inventario);
            Assert.AreEqual(12, loteInv.total_pallets);
        }

        [Test]
        public void TryParsearYValidarManifiesto_ReglasEstrictasExplicitoYPlantilla_RechazaAmbiguedadParidadDuplicadosYPesos()
        {
            // Contrato ambiguo (sin tipo_contrato y total_pallets != pedidos.Count)
            const string ambiguo = "{\"id_lote\":\"AMB\",\"total_pallets\":30,\"pedidos\":[{\"id_pallet\":\"P1\",\"peso_kg\":1000,\"coordenada_bodega\":\"P1-C1-F1\"}]}";
            Assert.IsFalse(RobotManagerEVE.TryParsearYValidarManifiesto(ambiguo, null, out _, out string errAmb));
            StringAssert.Contains("ambiguo", errAmb.ToLowerInvariant());

            // Paridad 1:1 rota en EXPLICITO
            const string paridadRota = "{\"tipo_contrato\":\"EXPLICITO\",\"id_lote\":\"PAR\",\"total_pallets\":3,\"pedidos\":[{\"id_pallet\":\"P1\",\"peso_kg\":1000,\"coordenada_bodega\":\"P1-C1-F1\"}]}";
            Assert.IsFalse(RobotManagerEVE.TryParsearYValidarManifiesto(paridadRota, null, out _, out string errPar));
            StringAssert.Contains("Paridad", errPar);

            // Duplicado de id_pallet en EXPLICITO
            const string dupId = "{\"tipo_contrato\":\"EXPLICITO\",\"id_lote\":\"DUP\",\"total_pallets\":2,\"pedidos\":[{\"id_pallet\":\"P1\",\"peso_kg\":1000,\"coordenada_bodega\":\"E1-P1-C1-F1\"},{\"id_pallet\":\"P1\",\"peso_kg\":1000,\"coordenada_bodega\":\"E3-P1-C1-F1\"}]}";
            Assert.IsFalse(RobotManagerEVE.TryParsearYValidarManifiesto(dupId, null, out _, out string errDup));
            StringAssert.Contains("Duplicado", errDup);

            // Peso fuera de rango (<850 o >1250) en EXPLICITO (cero Clamp silencioso)
            const string pesoBajo = "{\"tipo_contrato\":\"EXPLICITO\",\"id_lote\":\"PB\",\"total_pallets\":1,\"pedidos\":[{\"id_pallet\":\"P1\",\"peso_kg\":700,\"coordenada_bodega\":\"E1-P1-C1-F1\"}]}";
            Assert.IsFalse(RobotManagerEVE.TryParsearYValidarManifiesto(pesoBajo, null, out _, out _));

            const string pesoAlto = "{\"tipo_contrato\":\"EXPLICITO\",\"id_lote\":\"PA\",\"total_pallets\":1,\"pedidos\":[{\"id_pallet\":\"P1\",\"peso_kg\":1350,\"coordenada_bodega\":\"E1-P1-C1-F1\"}]}";
            Assert.IsFalse(RobotManagerEVE.TryParsearYValidarManifiesto(pesoAlto, null, out _, out _));

            // peso_total_kg inconsistente en EXPLICITO
            const string pesoTotalMal = "{\"tipo_contrato\":\"EXPLICITO\",\"id_lote\":\"PT\",\"total_pallets\":1,\"peso_total_kg\":1200,\"pedidos\":[{\"id_pallet\":\"P1\",\"peso_kg\":1000,\"coordenada_bodega\":\"E1-P1-C1-F1\"}]}";
            Assert.IsFalse(RobotManagerEVE.TryParsearYValidarManifiesto(pesoTotalMal, null, out _, out string errPt));
            StringAssert.Contains("peso_total_kg", errPt);

            // override_peso_kg fuera de rango en PLANTILLA
            const string ovMal = "{\"tipo_contrato\":\"PLANTILLA\",\"id_lote\":\"OV\",\"total_pallets\":10,\"override_peso_kg\":1500,\"pedidos\":[{\"id_pallet\":\"T1\",\"coordenada_bodega\":\"E1-P1-C1-F1\"}]}";
            Assert.IsFalse(RobotManagerEVE.TryParsearYValidarManifiesto(ovMal, null, out _, out string errOv));
            StringAssert.Contains("override_peso_kg", errOv);
        }

        [Test]
        public void TryParsearYValidarManifiesto_EntradasInvalidasOVacias_RetornaFalse()
        {
            string[] invalidos =
            {
                null,
                "",
                "   ",
                "{}",
                "{json_corrupto",
                "{\"id_lote\":\"VACIO\",\"total_pallets\":0,\"pedidos\":[]}",
                "{\"id_lote\":\"SIN_ID\",\"total_pallets\":0,\"pedidos\":[{\"codigo_sku\":\"X\"}]}"
            };

            for (int i = 0; i < invalidos.Length; i++)
            {
                bool ok = RobotManagerEVE.TryParsearYValidarManifiesto(
                    invalidos[i],
                    null,
                    out Manifiesto lote,
                    out string err);

                Assert.IsFalse(ok, $"El caso inválido #{i} no debería haberse aceptado.");
                Assert.IsNull(lote);
                Assert.IsNotEmpty(err);
            }
        }

        [Test]
        public void TryParsearYValidarManifiesto_BomUtf8YArregloRaiz_DeserializaCorrectamente()
        {
            string conBom = "\uFEFF" + File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Bandeja_ERP/01_Operativos/lote_30_pallets.json"));
            bool okBom = RobotManagerEVE.TryParsearYValidarManifiesto(conBom, null, out Manifiesto loteBom, out string errBom);

            Assert.IsTrue(okBom, errBom);
            Assert.IsNotNull(loteBom);
            Assert.AreEqual("LOTE-ERP-030", loteBom.id_lote);
            Assert.AreEqual(30, loteBom.total_pallets);

            const string arregloRaiz = "\uFEFF[{\"id_pallet\":\"PAL-ARR-01\",\"nombre_producto\":\"Aguila\",\"codigo_sku\":\"AGU-RUB-330\",\"peso_kg\":850,\"coordenada_bodega\":\"P1-C1-F1\"}]";
            bool okArray = RobotManagerEVE.TryParsearYValidarManifiesto(arregloRaiz, null, out Manifiesto loteArray, out string errArray);

            Assert.IsTrue(okArray, errArray);
            Assert.IsNotNull(loteArray);
            Assert.AreEqual(1, loteArray.pedidos.Count);
            Assert.AreEqual(1, loteArray.total_pallets);
            Assert.AreEqual("PAL-ARR-01", loteArray.pedidos[0].id_pallet);
        }

        [Test]
        public void SelectorArchivosWindows_NormalizarYResolverBandejaERP_PriorizaBandejaYSeparadoresWindows()
        {
            Assert.AreEqual("C:\\Builds\\Sistema\\Bandeja_ERP", SelectorArchivosWindows.NormalizarRutaWindows("C:/Builds/Sistema/Bandeja_ERP/"));
            Assert.AreEqual("C:\\", SelectorArchivosWindows.NormalizarRutaWindows("C:/"));

            string tempRoot = Path.Combine(Path.GetTempPath(), "TestBodegaERP_" + System.Guid.NewGuid().ToString("N"));
            string dataDir = Path.Combine(tempRoot, "SistemaLogistico_AMR_Data");
            string streamingDir = Path.Combine(dataDir, "StreamingAssets");
            string bandejaStreaming = Path.Combine(streamingDir, "Bandeja_ERP");
            string bandejaExe = Path.Combine(tempRoot, "Bandeja_ERP");

            try
            {
                Directory.CreateDirectory(streamingDir);
                Assert.AreEqual(streamingDir, SelectorArchivosWindows.ResolverDirectorioInicialBandejaERP(streamingDir, dataDir));

                Directory.CreateDirectory(bandejaStreaming);
                Assert.AreEqual(bandejaStreaming, SelectorArchivosWindows.ResolverDirectorioInicialBandejaERP(streamingDir, dataDir));

                Directory.CreateDirectory(bandejaExe);
                Assert.AreEqual(bandejaExe, SelectorArchivosWindows.ResolverDirectorioInicialBandejaERP(streamingDir, dataDir));
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }
    }
}
