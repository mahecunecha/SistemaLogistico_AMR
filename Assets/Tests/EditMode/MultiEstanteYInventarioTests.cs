using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace ProyectoBodega.Tests.EditMode
{
    public class MultiEstanteYInventarioTests
    {
        private readonly List<GameObject> objetosTemporales = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            RobotAMR.LimpiarEstaticosTrafico();
            RelojSimuladorTurno.ReiniciarRelojTurno(0.0f);
            for (int i = objetosTemporales.Count - 1; i >= 0; i--)
            {
                if (objetosTemporales[i] != null)
                {
                    Object.DestroyImmediate(objetosTemporales[i]);
                }
            }
            objetosTemporales.Clear();
        }

        private GameObject CrearObjeto(string nombre, Transform padre = null)
        {
            GameObject go = new GameObject(nombre);
            if (padre != null) go.transform.SetParent(padre, false);
            objetosTemporales.Add(go);
            return go;
        }

        private (GameObject raiz, Transform puntoAcople, Transform plataforma, Transform slot1, Transform slot2) CrearEstanteMock(
            string nombreEstante,
            float posX,
            string nombreSlot1,
            string nombreSlot2,
            bool esFrontalSur = false)
        {
            GameObject raiz = CrearObjeto(nombreEstante);
            raiz.transform.position = new Vector3(posX, 0f, esFrontalSur ? -48.95f : -16.80f);
            raiz.transform.rotation = Quaternion.Euler(0f, esFrontalSur ? 180f : 0f, 0f);

            GameObject ascensor = CrearObjeto("Ascensor_VLM", raiz.transform);
            ascensor.transform.position = new Vector3(posX, 0f, esFrontalSur ? -37.75f : -28.00f);

            GameObject plat = CrearObjeto("Plataforma_Ascensor", ascensor.transform);
            plat.transform.position = new Vector3(posX, 0.45186f, esFrontalSur ? -37.75f : -28.00f);

            GameObject rodillos = CrearObjeto("Estacion_Entrega_Rodillos", ascensor.transform);
            rodillos.transform.position = new Vector3(posX, 0.25886f, esFrontalSur ? -36.45f : -29.30f);

            GameObject acople = CrearObjeto("Punto_Acople_AMR", ascensor.transform);
            acople.transform.position = new Vector3(posX, 0.25886f, esFrontalSur ? -35.10f : -30.65f);
            acople.transform.rotation = Quaternion.Euler(0f, esFrontalSur ? 180f : 0f, 0f);

            GameObject nivel1 = CrearObjeto("Nivel_1", raiz.transform);
            nivel1.transform.position = new Vector3(posX, 0.40f, esFrontalSur ? -49.98f : -15.77f);
            GameObject slot1 = CrearObjeto(nombreSlot1, nivel1.transform);
            slot1.transform.position = new Vector3(posX - 1.50f, 0.40f, esFrontalSur ? -43.75f : -22.00f);
            CrearObjeto("Pallet_Stock", slot1.transform);

            GameObject nivel2 = CrearObjeto("Nivel_2", raiz.transform);
            nivel2.transform.position = new Vector3(posX, 2.85f, esFrontalSur ? -49.98f : -15.77f);
            GameObject slot2 = CrearObjeto(nombreSlot2, nivel2.transform);
            slot2.transform.position = new Vector3(posX + 1.50f, 2.85f, esFrontalSur ? -47.75f : -18.00f);
            CrearObjeto("Pallet_Stock", slot2.transform);

            return (raiz, acople.transform, plat.transform, slot1.transform, slot2.transform);
        }

        private List<(string idEstante, GameObject raiz, Transform puntoAcople, Transform plataforma, Transform slot1, Transform slot2)> RegistrarInventario336Slots(RobotManagerEVE eve)
        {
            var definiciones = new[]
            {
                (nombre: "ASRS_Estante_01",    id: "E1", x: -36.20f, s1: "E1-P1-C1-F1", s2: "E1-P1-C2-F1", sur: false),
                (nombre: "ASRS_Estante_Heroe", id: "E2", x: -21.20f, s1: "P1-C1-F1",    s2: "P1-C2-F1",    sur: false),
                (nombre: "ASRS_Estante_03",    id: "E3", x:  -6.20f, s1: "E3-P1-C1-F1", s2: "E3-P1-C2-F1", sur: false),
                (nombre: "ASRS_Estante_04",    id: "E4", x:   8.80f, s1: "E4-P1-C1-F1", s2: "E4-P1-C2-F1", sur: false),
                (nombre: "ASRS_Estante_05",    id: "E5", x: -36.20f, s1: "E5-P1-C1-F1", s2: "E5-P1-C2-F1", sur: true),
                (nombre: "ASRS_Estante_06",    id: "E6", x: -21.20f, s1: "E6-P1-C1-F1", s2: "E6-P1-C2-F1", sur: true),
                (nombre: "ASRS_Estante_07",    id: "E7", x:  -6.20f, s1: "E7-P1-C1-F1", s2: "E7-P1-C2-F1", sur: true),
                (nombre: "ASRS_Estante_08",    id: "E8", x:   8.80f, s1: "E8-P1-C1-F1", s2: "E8-P1-C2-F1", sur: true)
            };

            var racks = new List<(string idEstante, GameObject raiz, Transform puntoAcople, Transform plataforma, Transform slot1, Transform slot2)>(8);
            var inventario = new List<(string coordenada, string idEstante, Transform slotTransform, Transform puntoAcople)>(336);

            for (int r = 0; r < definiciones.Length; r++)
            {
                var def = definiciones[r];
                var mock = CrearEstanteMock(def.nombre, def.x, def.s1, def.s2, def.sur);
                racks.Add((def.id, mock.raiz, mock.puntoAcople, mock.plataforma, mock.slot1, mock.slot2));

                inventario.Add((def.s1, def.id, mock.slot1, mock.puntoAcople));
                inventario.Add((def.s2, def.id, mock.slot2, mock.puntoAcople));

                Transform nivel1 = mock.raiz.transform.Find("Nivel_1");
                for (int idx = 3; idx <= 42; idx++)
                {
                    int nivel = ((idx - 1) / 14) + 1;
                    int posEnNivel = ((idx - 1) % 14) + 1;
                    string lado = posEnNivel <= 7 ? "O" : "E";
                    int posCarril = posEnNivel <= 7 ? posEnNivel : (posEnNivel - 7);
                    string coord = $"{def.id}-N{nivel}-{lado}{posCarril:00}";

                    GameObject slotExtra = CrearObjeto(coord, nivel1);
                    slotExtra.transform.position = new Vector3(
                        def.x + (lado == "O" ? -1.50f : 1.50f),
                        0.40f + ((nivel - 1) * 2.40f),
                        def.sur ? (-42.00f - posCarril * 2.2f) : (-23.00f + posCarril * 2.2f));
                    CrearObjeto("Pallet_Stock", slotExtra.transform);
                    inventario.Add((coord, def.id, slotExtra.transform, mock.puntoAcople));
                }
            }

            eve.RegistrarInventarioLogico(inventario);
            return racks;
        }

        private static RobotAMR CrearAMRMock(GameObject go, string id, float bateriaPct)
        {
            RobotAMR amr = go.AddComponent<RobotAMR>();
            amr.idRobot = id;
            amr.bateriaActual = bateriaPct;
            amr.estadoActual = RobotAMR.EstadoRobot.Inactivo;
            return amr;
        }

        [Test]
        public void ResolucionMultiEstanteYLidarSelectivo_ResuelveCadaEstanteSinMezclarRacks()
        {
            var e1 = CrearEstanteMock("ASRS_Estante_01", -36.20f, "E1-P1-C1-F1", "E1-P1-C2-F1");
            var e2 = CrearEstanteMock("ASRS_Estante_Heroe", -21.20f, "P1-C1-F1", "P1-C2-F1");
            var e3 = CrearEstanteMock("ASRS_Estante_03", -6.20f, "E3-P1-C1-F1", "E3-P1-C2-F1");
            var e4 = CrearEstanteMock("ASRS_Estante_04", 8.80f, "E4-P1-C1-F1", "E4-P1-C2-F1");

            RobotAMR.RegistrarPuntosAcopleASRS(new[] { e1.puntoAcople, e2.puntoAcople, e3.puntoAcople, e4.puntoAcople });

            Assert.AreSame(e1.puntoAcople, RobotAMR.ResolverTransformPuntoAcopleASRS(e1.slot1));
            Assert.AreSame(e2.puntoAcople, RobotAMR.ResolverTransformPuntoAcopleASRS(e2.slot1));
            Assert.AreSame(e3.puntoAcople, RobotAMR.ResolverTransformPuntoAcopleASRS(e3.slot1));
            Assert.AreSame(e4.puntoAcople, RobotAMR.ResolverTransformPuntoAcopleASRS(e4.slot1));

            Assert.AreEqual(-36.20f, RobotAMR.ResolverPuntoAcopleFrontalASRS(e1.slot1).x, 1e-3f);
            Assert.AreEqual(-21.20f, RobotAMR.ResolverPuntoAcopleFrontalASRS(e2.slot1).x, 1e-3f);
            Assert.AreEqual(-6.20f, RobotAMR.ResolverPuntoAcopleFrontalASRS(e3.slot1).x, 1e-3f);
            Assert.AreEqual(8.80f, RobotAMR.ResolverPuntoAcopleFrontalASRS(e4.slot1).x, 1e-3f);
            Assert.AreEqual(-30.65f, RobotAMR.ResolverPuntoAcopleFrontalASRS(e4.slot1).z, 1e-3f);

            Assert.AreSame(e1.plataforma, RobotAMR.ResolverPlataformaAscensorASRS(e1.slot2));
            Assert.AreSame(e3.plataforma, RobotAMR.ResolverPlataformaAscensorASRS(e3.slot2));
            Assert.AreSame(e4.plataforma, RobotAMR.ResolverPlataformaAscensorASRS(e4.slot2));

            // LiDAR: solo silencia el estante objetivo (E1), nunca otros racks (E2/E3/E4)
            GameObject goAmr = CrearObjeto("Test_AMR_Lidar");
            RobotAMR amr = goAmr.AddComponent<RobotAMR>();
            amr.idRobot = "AMR-01";
            amr.bateriaActual = 80f;
            amr.AsignarMision(new Pedido { id_pallet = "PAL-E1", peso_kg = 1000f, coordenada_bodega = "E1-P1-C1-F1" }, e1.slot1, 0);

            Assert.IsTrue(amr.EsObjetivoDeAcoplamiento(e1.raiz.transform));
            Assert.IsTrue(amr.EsObjetivoDeAcoplamiento(e1.puntoAcople));
            Assert.IsFalse(amr.EsObjetivoDeAcoplamiento(e2.raiz.transform));
            Assert.IsFalse(amr.EsObjetivoDeAcoplamiento(e3.raiz.transform));
            Assert.IsFalse(amr.EsObjetivoDeAcoplamiento(e4.raiz.transform));

            // Evacuación ASRS detectada en Estante 04 (+8.80) y no solo en -21.20
            amr.estadoActual = RobotAMR.EstadoRobot.Transportando;
            amr.transform.position = new Vector3(8.80f, 0.25886f, -30.65f);
            Assert.IsTrue(amr.EstaEvacuandoEstacionASRS());
        }

        [Test]
        public void MutexPorPuntoAcopleAMR_BloqueaMismoEstanteYPermiteEstantesDistintos()
        {
            var e2 = CrearEstanteMock("ASRS_Estante_Heroe", -21.20f, "P1-C1-F1", "P1-C2-F1");
            var e3 = CrearEstanteMock("ASRS_Estante_03", -6.20f, "E3-P1-C1-F1", "E3-P1-C2-F1");
            RobotAMR.RegistrarPuntosAcopleASRS(new[] { e2.puntoAcople, e3.puntoAcople });

            // Dos slots distintos del MISMO estante comparten exactamente la misma clave Mutex (Punto_Acople_AMR)
            Transform claveSlot1 = RobotAMR.ResolverClaveMutexExtraccion(e2.slot1);
            Transform claveSlot2 = RobotAMR.ResolverClaveMutexExtraccion(e2.slot2);
            Transform claveEstante3 = RobotAMR.ResolverClaveMutexExtraccion(e3.slot1);
            Assert.AreSame(e2.puntoAcople, claveSlot1);
            Assert.AreSame(claveSlot1, claveSlot2);
            Assert.AreSame(e3.puntoAcople, claveEstante3);
            Assert.AreNotSame(claveSlot1, claveEstante3);

            GameObject go1 = CrearObjeto("Test_AMR_01_Mutex");
            go1.transform.position = new Vector3(-21.20f, 0.25886f, -30.65f);
            RobotAMR amr1 = go1.AddComponent<RobotAMR>();
            amr1.idRobot = "AMR-01";
            amr1.estadoActual = RobotAMR.EstadoRobot.En_Transito;

            GameObject go2 = CrearObjeto("Test_AMR_02_Mutex");
            go2.transform.position = new Vector3(-16.50f, 0.25886f, -32.00f);
            RobotAMR amr2 = go2.AddComponent<RobotAMR>();
            amr2.idRobot = "AMR-02";
            amr2.estadoActual = RobotAMR.EstadoRobot.En_Transito;

            // AMR-01 reserva E2 -> AMR-02 queda bloqueado en E2 aunque busque otro slot, pero puede reservar E3 libremente
            Assert.IsTrue(amr1.IntentarReservarZonaMutex(claveSlot1));
            Assert.AreEqual(amr1, RobotAMR.ObtenerPropietarioMutex(e2.puntoAcople));
            Assert.IsFalse(amr2.IntentarReservarZonaMutex(claveSlot2));
            Assert.IsTrue(amr2.IntentarReservarZonaMutex(claveEstante3));

            // Cuando AMR-01 evacúa físicamente y libera el Mutex, AMR-02 puede adquirir E2
            amr1.transform.position = new Vector3(-21.20f, 0.25886f, -34.00f);
            amr1.LiberarZonaMutex(claveSlot1, amr1);
            Assert.IsTrue(amr2.IntentarReservarZonaMutex(claveSlot2));
            Assert.AreEqual(amr2, RobotAMR.ObtenerPropietarioMutex(e2.puntoAcople));
        }

        [Test]
        public void InventarioAtomicoJSON_BalanceoMultiEstanteYDescuentoPermanenteAlEntregar()
        {
            var e1 = CrearEstanteMock("ASRS_Estante_01", -36.20f, "E1-P1-C1-F1", "E1-P1-C2-F1");
            var e2 = CrearEstanteMock("ASRS_Estante_Heroe", -21.20f, "P1-C1-F1", "P1-C2-F1");
            var e3 = CrearEstanteMock("ASRS_Estante_03", -6.20f, "E3-P1-C1-F1", "E3-P1-C2-F1");
            var e4 = CrearEstanteMock("ASRS_Estante_04", 8.80f, "E4-P1-C1-F1", "E4-P1-C2-F1");

            GameObject goTms = CrearObjeto("Test_TMS_Inv");
            ModuloDespachoTMS tms = goTms.AddComponent<ModuloDespachoTMS>();
            tms.muelleCamion01 = CrearObjeto("M1_Inv").transform;
            tms.muelleCamion02 = CrearObjeto("M2_Inv").transform;
            tms.muelleCamion03 = CrearObjeto("M3_Inv").transform;

            GameObject goEve = CrearObjeto("Test_EVE_Inv");
            RobotManagerEVE eve = goEve.AddComponent<RobotManagerEVE>();
            eve.gestorTMS = tms;
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(1.0f); // 7h restantes

            // Suscribir TMS mediante reflexión o directamente a través de evento enlazado en Iniciar/Registrar
            tms.OnEstibaConfirmadaEnCamion += (ped, cam, slot) => eve.ConfirmarDescuentoSlotEntregado(ped);

            eve.RegistrarInventarioLogico(new[]
            {
                ("E1-P1-C1-F1", "E1", e1.slot1, e1.puntoAcople),
                ("E1-P1-C2-F1", "E1", e1.slot2, e1.puntoAcople),
                ("P1-C1-F1",    "E2", e2.slot1, e2.puntoAcople),
                ("P1-C2-F1",    "E2", e2.slot2, e2.puntoAcople),
                ("E3-P1-C1-F1", "E3", e3.slot1, e3.puntoAcople),
                ("E3-P1-C2-F1", "E3", e3.slot2, e3.puntoAcople),
                ("E4-P1-C1-F1", "E4", e4.slot1, e4.puntoAcople),
                ("E4-P1-C2-F1", "E4", e4.slot2, e4.puntoAcople)
            });

            Assert.IsTrue(eve.InventarioEstanteriasActivo);
            Assert.AreEqual(8, eve.CapacidadTotalInventarioSlots);
            Assert.AreEqual(8, eve.StockDisponibleTotal);

            // 1. Rechazo atómico por coordenada inexistente (0 pedidos admitidos, stock intacto)
            Manifiesto loteCoordInvalida = new Manifiesto
            {
                id_lote = "LOTE-BAD-COORD",
                total_pallets = 2,
                pedidos = new List<Pedido>
                {
                    new Pedido { id_pallet = "PAL-OK", peso_kg = 1000f, coordenada_bodega = "E1-P1-C1-F1" },
                    new Pedido { id_pallet = "PAL-BAD", peso_kg = 1000f, coordenada_bodega = "E9-NO-EXISTE" }
                }
            };
            eve.EvaluarIngestaAutonoma(loteCoordInvalida);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Rechazado, eve.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(0, eve.palletsEnColaWMS);
            Assert.AreEqual(8, eve.StockDisponibleTotal);
            StringAssert.Contains("COORDENADA INEXISTENTE", eve.UltimaEvaluacionSLA.FeedbackTecnico);

            // 2. Rechazo atómico por falta de stock (pide 10 cuando solo hay 8)
            Manifiesto loteSinStock = new Manifiesto
            {
                tipo_contrato = Manifiesto.ContratoPlantilla,
                id_lote = "LOTE-EXCESO-STOCK",
                total_pallets = 10,
                pedidos = new List<Pedido>
                {
                    new Pedido { id_pallet = "PAL-1", peso_kg = 1000f, coordenada_bodega = "P1-C1-F1" }
                }
            };
            eve.EvaluarIngestaAutonoma(loteSinStock);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Rechazado, eve.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(0, eve.palletsEnColaWMS);
            Assert.AreEqual(8, eve.StockDisponibleTotal);
            StringAssert.Contains("STOCK INSUFICIENTE", eve.UltimaEvaluacionSLA.FeedbackTecnico);

            // 3. Admisión válida de lote de 4 pedidos (uno en E1, otro en E1, otro en E3 y otro en E4)
            Manifiesto loteValido = new Manifiesto
            {
                id_lote = "LOTE-4-OK",
                total_pallets = 4,
                pedidos = new List<Pedido>
                {
                    new Pedido { id_pallet = "PAL-101", peso_kg = 950f,  coordenada_bodega = "E1-P1-C1-F1" },
                    new Pedido { id_pallet = "PAL-102", peso_kg = 1050f, coordenada_bodega = "E1-P1-C2-F1" },
                    new Pedido { id_pallet = "PAL-103", peso_kg = 1000f, coordenada_bodega = "E3-P1-C1-F1" },
                    new Pedido { id_pallet = "PAL-104", peso_kg = 1100f, coordenada_bodega = "E4-P1-C1-F1" }
                }
            };
            eve.EvaluarIngestaAutonoma(loteValido);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Aprobado1AMR, eve.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(4, eve.palletsEnColaWMS);
            Assert.AreEqual(4, eve.StockDisponibleTotal);
            Assert.AreEqual(4, eve.StockReservadoOEnTransito);
            Assert.IsTrue(eve.TryObtenerEstadoSlot("E1-P1-C1-F1", out var estE1));
            Assert.AreEqual(RobotManagerEVE.EstadoSlotInventario.ReservadoEnCola, estE1);

            // 4. Rechazo atómico si un nuevo lote pide una coordenada ya reservada/agotada
            Manifiesto loteRepetido = new Manifiesto
            {
                id_lote = "LOTE-REPETIDO",
                total_pallets = 2,
                pedidos = new List<Pedido>
                {
                    new Pedido { id_pallet = "PAL-201", peso_kg = 1000f, coordenada_bodega = "P1-C1-F1" },
                    new Pedido { id_pallet = "PAL-202", peso_kg = 1000f, coordenada_bodega = "E1-P1-C1-F1" }
                }
            };
            eve.EvaluarIngestaAutonoma(loteRepetido);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Rechazado, eve.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(4, eve.palletsEnColaWMS);
            Assert.AreEqual(4, eve.StockDisponibleTotal);

            // 5. Reparto balanceado: si AMR-01 ya va a E1, AMR-02 prioriza E3 en vez de E1-P1-C2-F1
            GameObject goR1 = CrearObjeto("Test_AMR_Bal_1");
            RobotAMR r1 = goR1.AddComponent<RobotAMR>();
            r1.idRobot = "AMR-01";
            r1.bateriaActual = 80f;
            r1.AsignarMision(loteValido.pedidos[0], e1.slot1, 0);

            GameObject goR2 = CrearObjeto("Test_AMR_Bal_2");
            RobotAMR r2 = goR2.AddComponent<RobotAMR>();
            r2.idRobot = "AMR-02";
            r2.bateriaActual = 80f;

            eve.robotAMR_01 = r1;
            eve.robotAMR_02 = r2;

            Pedido siguienteParaR2 = eve.SeleccionarSiguientePedidoBalanceado(r2, out bool esReasig, out _);
            Assert.IsFalse(esReasig);
            Assert.IsNotNull(siguienteParaR2);
            Assert.AreEqual("E3-P1-C1-F1", siguienteParaR2.coordenada_bodega);

            // 6. Extracción (EnTransito) y Descuento permanente vía TMS.RegistrarEstibaEnCamion (Entregado)
            GameObject visualE1 = e1.slot1.Find("Pallet_Stock").gameObject;
            Assert.IsTrue(visualE1.activeSelf);

            eve.NotificarSlotExtraidoEnTransito(loteValido.pedidos[0], e1.slot1);
            Assert.IsTrue(eve.TryObtenerEstadoSlot("E1-P1-C1-F1", out var estEnTransito));
            Assert.AreEqual(RobotManagerEVE.EstadoSlotInventario.EnTransito, estEnTransito);
            Assert.IsFalse(visualE1.activeSelf);

            tms.ConsultarMuelleDestino(loteValido.pedidos[0], out int cam, out int slotLifo);
            tms.RegistrarEstibaEnCamion(cam, loteValido.pedidos[0], null, slotLifo);

            Assert.IsTrue(eve.TryObtenerEstadoSlot("E1-P1-C1-F1", out var estEntregado));
            Assert.AreEqual(RobotManagerEVE.EstadoSlotInventario.Entregado, estEntregado);
            Assert.AreEqual(1, eve.StockEntregadoTotal);
            Assert.IsFalse(visualE1.activeSelf);
        }

        [Test]
        public void ResolucionOchoEstantesNorteYSur_Acople180YGuardiaSCADA()
        {
            Assert.AreEqual(8, GuardiaIntegridadSCADA.NombresEstantesOperativosASRS.Length);

            var e1 = CrearEstanteMock("ASRS_Estante_01",    -36.20f, "E1-P1-C1-F1", "E1-P1-C2-F1", esFrontalSur: false);
            var e2 = CrearEstanteMock("ASRS_Estante_Heroe", -21.20f, "P1-C1-F1",    "P1-C2-F1",    esFrontalSur: false);
            var e3 = CrearEstanteMock("ASRS_Estante_03",     -6.20f, "E3-P1-C1-F1", "E3-P1-C2-F1", esFrontalSur: false);
            var e4 = CrearEstanteMock("ASRS_Estante_04",      8.80f, "E4-P1-C1-F1", "E4-P1-C2-F1", esFrontalSur: false);
            var e5 = CrearEstanteMock("ASRS_Estante_05",    -36.20f, "E5-P1-C1-F1", "E5-P1-C2-F1", esFrontalSur: true);
            var e6 = CrearEstanteMock("ASRS_Estante_06",    -21.20f, "E6-P1-C1-F1", "E6-P1-C2-F1", esFrontalSur: true);
            var e7 = CrearEstanteMock("ASRS_Estante_07",     -6.20f, "E7-P1-C1-F1", "E7-P1-C2-F1", esFrontalSur: true);
            var e8 = CrearEstanteMock("ASRS_Estante_08",      8.80f, "E8-P1-C1-F1", "E8-P1-C2-F1", esFrontalSur: true);

            RobotAMR.RegistrarPuntosAcopleASRS(new[]
            {
                e1.puntoAcople, e2.puntoAcople, e3.puntoAcople, e4.puntoAcople,
                e5.puntoAcople, e6.puntoAcople, e7.puntoAcople, e8.puntoAcople
            });

            Assert.AreSame(e5.puntoAcople, RobotAMR.ResolverTransformPuntoAcopleASRS(e5.slot1));
            Assert.AreSame(e6.puntoAcople, RobotAMR.ResolverTransformPuntoAcopleASRS(e6.slot1));
            Assert.AreSame(e7.puntoAcople, RobotAMR.ResolverTransformPuntoAcopleASRS(e7.slot1));
            Assert.AreSame(e8.puntoAcople, RobotAMR.ResolverTransformPuntoAcopleASRS(e8.slot1));

            Assert.AreEqual(-30.65f, RobotAMR.ResolverPuntoAcopleFrontalASRS(e1.slot1).z, 1e-3f);
            Assert.AreEqual(-35.10f, RobotAMR.ResolverPuntoAcopleFrontalASRS(e5.slot1).z, 1e-3f);
            Assert.AreEqual(8.80f, RobotAMR.ResolverPuntoAcopleFrontalASRS(e8.slot1).x, 1e-3f);
            Assert.AreEqual(-35.10f, RobotAMR.ResolverPuntoAcopleFrontalASRS(e8.slot1).z, 1e-3f);

            Quaternion rotNorte = RobotAMR.ResolverRotacionAcopleASRS(e1.slot1);
            Quaternion rotSur = RobotAMR.ResolverRotacionAcopleASRS(e5.slot1);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(rotNorte.eulerAngles.y, 0f)), 0.1f);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(rotSur.eulerAngles.y, 180f)), 0.1f);

            Assert.IsTrue(RobotAMR.EsEstacionTransferenciaFrontalASRS(e5.slot1, e5.slot1.position));
            Assert.IsTrue(RobotAMR.EsEstacionTransferenciaFrontalASRS(e8.slot1, e8.slot1.position));

            Assert.IsTrue(RobotAMR.EstaEnBolsilloAcopleASRS(new Vector3(-36.20f, 0.25886f, -35.10f), e5.puntoAcople));
            Assert.IsTrue(RobotAMR.EstaEnBolsilloAcopleASRS(new Vector3(-36.20f, 0.25886f, -34.00f), e5.puntoAcople));
            Assert.IsFalse(RobotAMR.EstaEnBolsilloAcopleASRS(new Vector3(-36.20f, 0.25886f, -30.65f), e5.puntoAcople));

            RobotAMR amr = CrearAMRMock(CrearObjeto("Test_AMR_Sur_Lidar"), "AMR-01", 80f);
            amr.AsignarMision(new Pedido { id_pallet = "PAL-E5", peso_kg = 1000f, coordenada_bodega = "E5-P1-C1-F1" }, e5.slot1, 0);

            Assert.IsTrue(amr.EsObjetivoDeAcoplamiento(e5.raiz.transform));
            Assert.IsTrue(amr.EsObjetivoDeAcoplamiento(e5.puntoAcople));
            Assert.IsFalse(amr.EsObjetivoDeAcoplamiento(e1.raiz.transform));
            Assert.IsFalse(amr.EsObjetivoDeAcoplamiento(e6.raiz.transform));
        }

        [Test]
        public void Inventario336SlotsOchoEstanterias_RechazoAtomicoYDescuentoDefinitivo()
        {
            ModuloDespachoTMS tms = CrearObjeto("Test_TMS_336").AddComponent<ModuloDespachoTMS>();
            tms.muelleCamion01 = CrearObjeto("M1_336").transform;
            tms.muelleCamion02 = CrearObjeto("M2_336").transform;
            tms.muelleCamion03 = CrearObjeto("M3_336").transform;

            RobotManagerEVE eve = CrearObjeto("Test_EVE_336").AddComponent<RobotManagerEVE>();
            eve.gestorTMS = tms;
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(0.0f); // 8.0h restantes -> techo SLA = 640 pal, compuerta física = 336 slots
            tms.OnEstibaConfirmadaEnCamion += (ped, cam, slot) => eve.ConfirmarDescuentoSlotEntregado(ped);

            var racks = RegistrarInventario336Slots(eve);
            Assert.AreEqual(8, eve.CantidadEstantesOperativos);
            Assert.AreEqual(336, eve.CapacidadTotalInventarioSlots);
            Assert.AreEqual(336, eve.StockDisponibleTotal);

            string bandejaDir = Path.Combine(Application.streamingAssetsPath, "Bandeja_ERP");
            string[] jsonsBandeja =
            {
                "01_Operativos/lote_08_explicito_1a1.json",
                "01_Operativos/lote_30_pallets.json",
                "01_Operativos/lote_120_pallets_dual.json",
                "02_Pruebas_Filtros/lote_pesado_2amr_alerta78.json",
                "02_Pruebas_Filtros/lote_rechazo_coordenada_inexistente.json",
                "02_Pruebas_Filtros/lote_360_rechazo_exceso_stock.json"
            };
            var lotesParseados = new Dictionary<string, Manifiesto>();
            for (int i = 0; i < jsonsBandeja.Length; i++)
            {
                string ruta = Path.Combine(bandejaDir, jsonsBandeja[i]);
                Assert.IsTrue(File.Exists(ruta), $"Falta {jsonsBandeja[i]} en Bandeja_ERP.");
                Assert.IsTrue(
                    RobotManagerEVE.TryParsearYValidarManifiesto(File.ReadAllText(ruta), null, out Manifiesto m, out string err),
                    $"{jsonsBandeja[i]}: {err}");
                lotesParseados[Path.GetFileName(jsonsBandeja[i])] = m;
            }

            // 1. Rechazo atómico Todo o Nada por coordenada inexistente (E9-P1-C1-F1)
            eve.EvaluarIngestaAutonoma(lotesParseados["lote_rechazo_coordenada_inexistente.json"]);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Rechazado, eve.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(0, eve.palletsEnColaWMS);
            Assert.AreEqual(336, eve.StockDisponibleTotal);
            StringAssert.Contains("COORDENADA INEXISTENTE", eve.UltimaEvaluacionSLA.FeedbackTecnico);

            // 2. Rechazo atómico por exceso sobre tope físico de 336 slots (360 pallets)
            eve.EvaluarIngestaAutonoma(lotesParseados["lote_360_rechazo_exceso_stock.json"]);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Rechazado, eve.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(0, eve.palletsEnColaWMS);
            Assert.AreEqual(336, eve.StockDisponibleTotal);
            StringAssert.Contains("STOCK INSUFICIENTE", eve.UltimaEvaluacionSLA.FeedbackTecnico);

            // 3. Admisión válida y descuento definitivo tras extracción + entrega TMS en estantería frontal E5
            Manifiesto lote30 = lotesParseados["lote_30_pallets.json"];
            eve.EvaluarIngestaAutonoma(lote30);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Aprobado1AMR, eve.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(30, eve.palletsEnColaWMS);
            Assert.AreEqual(306, eve.StockDisponibleTotal);
            Assert.IsTrue(eve.TryObtenerEstadoSlot("E5-P1-C1-F1", out var estRes));
            Assert.AreEqual(RobotManagerEVE.EstadoSlotInventario.ReservadoEnCola, estRes);

            Pedido pedidoE5 = null;
            for (int i = 0; i < eve.ColaPedidosPendientesWMS.Count; i++)
            {
                if (eve.ColaPedidosPendientesWMS[i].coordenada_bodega == "E5-P1-C1-F1")
                {
                    pedidoE5 = eve.ColaPedidosPendientesWMS[i];
                    break;
                }
            }
            Assert.IsNotNull(pedidoE5);

            GameObject visualE5 = racks[4].slot1.Find("Pallet_Stock").gameObject;
            Assert.IsTrue(visualE5.activeSelf);

            eve.NotificarSlotExtraidoEnTransito(pedidoE5, racks[4].slot1);
            Assert.IsTrue(eve.TryObtenerEstadoSlot("E5-P1-C1-F1", out var estTransito));
            Assert.AreEqual(RobotManagerEVE.EstadoSlotInventario.EnTransito, estTransito);
            Assert.IsFalse(visualE5.activeSelf);

            tms.ConsultarMuelleDestino(pedidoE5, out int cam, out int slotLifo);
            tms.RegistrarEstibaEnCamion(cam, pedidoE5, null, slotLifo);

            Assert.IsTrue(eve.TryObtenerEstadoSlot("E5-P1-C1-F1", out var estEntregado));
            Assert.AreEqual(RobotManagerEVE.EstadoSlotInventario.Entregado, estEntregado);
            Assert.AreEqual(1, eve.StockEntregadoTotal);
            Assert.IsFalse(visualE5.activeSelf);
        }

        [Test]
        public void AcumulacionLotesDe30_ActivaAMR02AlSuperarUmbral85PorCiento()
        {
            Assert.AreEqual(18.0f, RobotManagerEVE.TasaNominalPalletHora1AMR, 1e-3f);

            ModuloDespachoTMS tms = CrearObjeto("Test_TMS_Acum30").AddComponent<ModuloDespachoTMS>();
            tms.muelleCamion01 = CrearObjeto("M1_Acum30").transform;
            tms.muelleCamion02 = CrearObjeto("M2_Acum30").transform;
            tms.muelleCamion03 = CrearObjeto("M3_Acum30").transform;

            RobotManagerEVE eve = CrearObjeto("Test_EVE_Acum30").AddComponent<RobotManagerEVE>();
            eve.gestorTMS = tms;
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(0.0f);
            eve.robotAMR_01 = CrearAMRMock(CrearObjeto("AMR01_Acum30"), "AMR-01", 80f);
            eve.robotAMR_02 = CrearAMRMock(CrearObjeto("AMR02_Acum30"), "AMR-02", 80f);
            eve.robotAMR_03 = CrearAMRMock(CrearObjeto("AMR03_Acum30"), "AMR-03", 80f);

            RegistrarInventario336Slots(eve);

            Manifiesto primerLote30 = new Manifiesto
            {
                tipo_contrato = Manifiesto.ContratoPlantilla,
                id_lote = "LOTE-30-A",
                total_pallets = 30,
                peso_total_kg = 30000f,
                pedidos = new List<Pedido>
                {
                    new Pedido { id_pallet = "PAL-A1", peso_kg = 1000f, coordenada_bodega = "E1-P1-C1-F1" }
                }
            };

            eve.EvaluarIngestaAutonoma(primerLote30);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Aprobado1AMR, eve.UltimaEvaluacionSLA.Decision);
            Assert.IsFalse(eve.flotaEscaladaDual);
            Assert.AreEqual(30, eve.palletsEnColaWMS);
            Assert.GreaterOrEqual(eve.EficienciaUnitariaAMR01, RobotManagerEVE.UmbralEficienciaSegundoAMR);

            Manifiesto segundoLote30 = new Manifiesto
            {
                tipo_contrato = Manifiesto.ContratoPlantilla,
                id_lote = "LOTE-30-B",
                total_pallets = 30,
                peso_total_kg = 30000f,
                pedidos = new List<Pedido>
                {
                    new Pedido { id_pallet = "PAL-B1", peso_kg = 1000f, coordenada_bodega = "E5-P1-C1-F1" }
                }
            };

            // Eficiencia operativa pura en base 1000 kg se mantiene al 100%; la presión SLA de cola dispara el apoyo dual
            Assert.AreEqual(100.0f, RobotManagerEVE.CalcularEficienciaUnitariaAMR(1000f, 80f, 60, 8.0f, 1), 1e-2f);
            Assert.Less(RobotManagerEVE.CalcularFactorHolguraTemporalSLA(60, 8.0f, 1), RobotManagerEVE.UmbralEficienciaSegundoAMR / 100f);

            eve.EvaluarIngestaAutonoma(segundoLote30);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.EscaladoDual2AMRs, eve.UltimaEvaluacionSLA.Decision);
            Assert.IsTrue(eve.flotaEscaladaDual);
            Assert.AreEqual(2, eve.UltimaEvaluacionSLA.AMRRequeridos);
            Assert.AreEqual(60, eve.palletsEnColaWMS);
            Assert.GreaterOrEqual(eve.EficienciaPromedioDual, RobotManagerEVE.UmbralEficienciaDualBuzon);
        }

        [Test]
        public void EficienciaPromedioDualBajo78_EnviaMotivoExplicitoAlBuzonSinDetenerTurno()
        {
            DashboardUI uiPrevia = DashboardUI.Instance;
            ModuloDespachoTMS tmsPrevio = ModuloDespachoTMS.Instance;
            PropertyInfo propUi = typeof(DashboardUI).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            PropertyInfo propTms = typeof(ModuloDespachoTMS).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);

            try
            {
                DashboardUI ui = CrearObjeto("Test_UI_Buzon78").AddComponent<DashboardUI>();
                propUi?.SetValue(null, ui);

                ModuloDespachoTMS tms = CrearObjeto("Test_TMS_Buzon78").AddComponent<ModuloDespachoTMS>();
                propTms?.SetValue(null, tms);
                tms.muelleCamion01 = CrearObjeto("M1_Buzon78").transform;
                tms.muelleCamion02 = CrearObjeto("M2_Buzon78").transform;
                tms.muelleCamion03 = CrearObjeto("M3_Buzon78").transform;

                RobotManagerEVE eve = CrearObjeto("Test_EVE_Buzon78").AddComponent<RobotManagerEVE>();
                eve.gestorTMS = tms;
                RelojSimuladorTurno.EstablecerHoraSimuladorInterno(0.0f);
                eve.turnoIniciado = true;
                eve.ReiniciarContadoresIncidentesTurno();
                eve.robotAMR_01 = CrearAMRMock(CrearObjeto("AMR01_Buzon78"), "AMR-01", 80f);
                eve.robotAMR_02 = CrearAMRMock(CrearObjeto("AMR02_Buzon78"), "AMR-02", 80f);
                eve.robotAMR_03 = CrearAMRMock(CrearObjeto("AMR03_Buzon78"), "AMR-03", 80f);

                RegistrarInventario336Slots(eve);

                string rutaPesado = Path.Combine(Application.streamingAssetsPath, "Bandeja_ERP", "02_Pruebas_Filtros", "lote_pesado_2amr_alerta78.json");
                Assert.IsTrue(File.Exists(rutaPesado));
                Assert.IsTrue(RobotManagerEVE.TryParsearYValidarManifiesto(File.ReadAllText(rutaPesado), null, out Manifiesto lotePesado, out string err), err);

                eve.EvaluarIngestaAutonoma(lotePesado);

                Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.EscaladoDual2AMRs, eve.UltimaEvaluacionSLA.Decision);
                Assert.IsTrue(eve.flotaEscaladaDual);
                Assert.Less(eve.EficienciaPromedioDual, RobotManagerEVE.UmbralEficienciaDualBuzon);
                Assert.IsTrue(eve.AlertaEficienciaDualActiva);
                StringAssert.Contains("Motivo (<78%)", eve.UltimoDiagnosticoEficienciaDual);
                StringAssert.Contains("sobrepeso", eve.UltimoDiagnosticoEficienciaDual);
                Assert.GreaterOrEqual(ui.HistorialFeedbackSupervisor.Count, 1);
                StringAssert.Contains("Motivo (<78%)", ui.HistorialFeedbackSupervisor[0]);

                Assert.IsFalse(eve.operacionDetenidaPorSeguridad);
                Assert.IsFalse(eve.turnoEnFaseCritica);
                Assert.IsFalse(eve.turnoCerrado);
                Assert.IsTrue(eve.turnoIniciado);
            }
            finally
            {
                propUi?.SetValue(null, uiPrevia);
                propTms?.SetValue(null, tmsPrevio);
            }
        }

        [Test]
        public void RutaOrtogonalASRS_SinRackOrigenExplicito_NoDesviaAlFondoE2_E4E8E1()
        {
            var e1 = CrearEstanteMock("ASRS_Estante_01", -36.20f, "E1-P1-C1-F1", "E1-P1-C2-F1", esFrontalSur: false);
            var e4 = CrearEstanteMock("ASRS_Estante_04", 8.80f, "E4-P1-C1-F1", "E4-P1-C2-F1", esFrontalSur: false);
            var e8 = CrearEstanteMock("ASRS_Estante_08", 8.80f, "E8-P1-C1-F1", "E8-P1-C2-F1", esFrontalSur: true);
            RobotAMR.RegistrarPuntosAcopleASRS(new[] { e1.puntoAcople, e4.puntoAcople, e8.puntoAcople });

            Assert.AreEqual(8.80f, RobotAMR.ResolverPuntoAcopleFrontalASRS(null, e4.puntoAcople.position, tienePosicionFallback: true).x, 1e-3f);
            Assert.AreEqual(-30.65f, RobotAMR.ResolverPuntoAcopleFrontalASRS(null, e4.puntoAcople.position, tienePosicionFallback: true).z, 1e-3f);
            Assert.AreEqual(8.80f, RobotAMR.ResolverPuntoAcopleFrontalASRS(null, e8.puntoAcople.position, tienePosicionFallback: true).x, 1e-3f);
            Assert.AreEqual(-35.10f, RobotAMR.ResolverPuntoAcopleFrontalASRS(null, e8.puntoAcople.position, tienePosicionFallback: true).z, 1e-3f);
            Assert.AreEqual(-36.20f, RobotAMR.ResolverPuntoAcopleFrontalASRS(null, e1.puntoAcople.position, tienePosicionFallback: true).x, 1e-3f);
            Assert.AreEqual(-30.65f, RobotAMR.ResolverPuntoAcopleFrontalASRS(null, e1.puntoAcople.position, tienePosicionFallback: true).z, 1e-3f);

            // Sin puntos registrados en escena también debe preservar X real sin caer en -21.20
            RobotAMR.LimpiarEstaticosTrafico();
            Assert.AreEqual(8.80f, RobotAMR.ResolverPuntoAcopleFrontalASRS(null, new Vector3(8.80f, 0f, -30.65f), tienePosicionFallback: true).x, 1e-3f);
            Assert.AreEqual(-30.65f, RobotAMR.ResolverPuntoAcopleFrontalASRS(null, new Vector3(8.80f, 0f, -30.65f), tienePosicionFallback: true).z, 1e-3f);

            RobotAMR.RegistrarPuntosAcopleASRS(new[] { e1.puntoAcople, e4.puntoAcople, e8.puntoAcople });
            RobotAMR amr = CrearAMRMock(CrearObjeto("AMR_Route_Test"), "AMR-01", 80f);
            Vector3 muelle01 = new Vector3(22.06f, 1.75f, 4.55f);
            Vector3 muelle02 = new Vector3(36.38f, 1.75f, 4.55f);
            var nodos = new List<Vector3>(8);

            // E4 -> Muelle 01 (con rackOrigen = null y explícito): ningún nodo retrocede hacia -21.20
            amr.PrevisualizarNodosRutaOrtogonal(e4.puntoAcople.position, muelle01, nodos, rackOrigen: null);
            Assert.GreaterOrEqual(nodos.Count, 4);
            for (int i = 0; i < nodos.Count; i++) Assert.GreaterOrEqual(nodos[i].x, 8.75f);

            amr.PrevisualizarNodosRutaOrtogonal(e4.puntoAcople.position, muelle01, nodos, rackOrigen: e4.slot1);
            Assert.GreaterOrEqual(nodos.Count, 4);
            for (int i = 0; i < nodos.Count; i++) Assert.GreaterOrEqual(nodos[i].x, 8.75f);

            // E8 -> Muelle 02 (sur, rackOrigen = null y explícito): ningún nodo retrocede hacia -21.20
            amr.PrevisualizarNodosRutaOrtogonal(e8.puntoAcople.position, muelle02, nodos, rackOrigen: null);
            Assert.GreaterOrEqual(nodos.Count, 4);
            for (int i = 0; i < nodos.Count; i++) Assert.GreaterOrEqual(nodos[i].x, 8.75f);

            amr.PrevisualizarNodosRutaOrtogonal(e8.puntoAcople.position, muelle02, nodos, rackOrigen: e8.slot1);
            Assert.GreaterOrEqual(nodos.Count, 4);
            for (int i = 0; i < nodos.Count; i++) Assert.GreaterOrEqual(nodos[i].x, 8.75f);

            // E1 -> Muelle 01 (sale recto desde X=-36.20 hacia avenida Este Z=-34.00)
            amr.PrevisualizarNodosRutaOrtogonal(e1.puntoAcople.position, muelle01, nodos, rackOrigen: null);
            Assert.GreaterOrEqual(nodos.Count, 4);
            Assert.AreEqual(-36.20f, nodos[1].x, 0.25f);
            Assert.AreEqual(-34.00f, nodos[1].z, 0.25f);
        }

        [Test]
        public void Catalogo336PesosVariados_PlantillaHeredaPesoRealYBalanceConMermaCierraExacto()
        {
            ModuloDespachoTMS tms = CrearObjeto("Test_TMS_M1Cat").AddComponent<ModuloDespachoTMS>();
            tms.muelleCamion01 = CrearObjeto("M1_M1Cat").transform;
            tms.muelleCamion02 = CrearObjeto("M2_M1Cat").transform;
            tms.muelleCamion03 = CrearObjeto("M3_M1Cat").transform;

            RobotManagerEVE eve = CrearObjeto("Test_EVE_M1Cat").AddComponent<RobotManagerEVE>();
            eve.gestorTMS = tms;
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(0.0f);
            tms.OnEstibaConfirmadaEnCamion += (ped, cam, slot) => eve.ConfirmarDescuentoSlotEntregado(ped);

            RegistrarInventario336Slots(eve);
            Assert.AreEqual(336, eve.CapacidadTotalInventarioSlots);

            // Verificar unicidad de IdPalletStock, rango [850, 1250] y media exacta ~1,000 kg en catálogo 336
            var idsStock = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            var pesosDistintos = new HashSet<float>();
            double sumaPesos = 0d;
            foreach (var kvp in eve.InventarioSlotsBodega)
            {
                var reg = kvp.Value;
                Assert.IsNotEmpty(reg.IdPalletStock);
                Assert.IsTrue(idsStock.Add(reg.IdPalletStock), $"IdPalletStock duplicado: {reg.IdPalletStock}");
                Assert.IsNotEmpty(reg.CodigoSKU);
                Assert.IsNotEmpty(reg.NombreProducto);
                Assert.GreaterOrEqual(reg.PesoRealKg, Pedido.PesoMinimoIndustrialKg);
                Assert.LessOrEqual(reg.PesoRealKg, Pedido.PesoMaximoIndustrialKg);
                pesosDistintos.Add(reg.PesoRealKg);
                sumaPesos += reg.PesoRealKg;
            }
            Assert.GreaterOrEqual(pesosDistintos.Count, 10);
            Assert.AreEqual(1000.0, sumaPesos / 336.0, 1e-2);

            // Ingesta PLANTILLA con usar_peso_inventario=true hereda pesos variados (no se aplana a 1000 kg)
            string rutaLote30 = Path.Combine(Application.streamingAssetsPath, "Bandeja_ERP", "01_Operativos", "lote_30_pallets.json");
            Assert.IsTrue(RobotManagerEVE.TryParsearYValidarManifiesto(File.ReadAllText(rutaLote30), null, out Manifiesto lote30, out string err30), err30);
            eve.EvaluarIngestaAutonoma(lote30);
            Assert.AreEqual(30, eve.ColaPedidosPendientesWMS.Count);

            var pesosEnCola = new HashSet<float>();
            for (int i = 0; i < eve.ColaPedidosPendientesWMS.Count; i++)
            {
                Pedido p = eve.ColaPedidosPendientesWMS[i];
                Assert.IsNotEmpty(p.id_pallet_stock);
                Assert.IsTrue(eve.TryObtenerRegistroSlot(p.coordenada_bodega, out var regSlot));
                Assert.AreEqual(regSlot.PesoRealKg, p.peso_kg, 1e-3f);
                pesosEnCola.Add(p.peso_kg);
            }
            Assert.Greater(pesosEnCola.Count, 1, "Los pesos heredados del inventario no deben aplanarse a un único valor.");

            // Transición Reservado -> EnTransito -> Entregado y otro Reservado -> EnTransito -> Merma
            Pedido pEntregar = eve.ColaPedidosPendientesWMS[0];
            Pedido pMerma = eve.ColaPedidosPendientesWMS[1];
            eve.NotificarSlotExtraidoEnTransito(pEntregar);
            tms.ConsultarMuelleDestino(pEntregar, out int cEnt, out int sEnt);
            tms.RegistrarEstibaEnCamion(cEnt, pEntregar, null, sEnt);

            eve.NotificarSlotExtraidoEnTransito(pMerma);
            Assert.IsTrue(eve.RegistrarSlotComoMerma(pMerma, "Carga dañada en bahía durante prueba M1"));

            var balance = eve.ObtenerBalanceInventarioTurno();
            Assert.AreEqual(336, balance.StockInicial);
            Assert.AreEqual(306, balance.EnRack);
            Assert.AreEqual(28, balance.Reservado);
            Assert.AreEqual(0, balance.EnTransito);
            Assert.AreEqual(1, balance.Entregado);
            Assert.AreEqual(1, balance.Merma);
            Assert.IsTrue(balance.BalanceCerradoOk);
        }
    }
}
