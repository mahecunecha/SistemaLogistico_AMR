using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProyectoBodega.Tests.PlayMode
{
    public class FlujoBaseYSeguridadPlayModeTests
    {
        private readonly List<GameObject> objetosTemporales = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = objetosTemporales.Count - 1; i >= 0; i--)
            {
                GameObject go = objetosTemporales[i];
                if (go == null) continue;

                MonoBehaviour[] behaviours = go.GetComponents<MonoBehaviour>();
                for (int b = 0; b < behaviours.Length; b++)
                {
                    if (behaviours[b] != null)
                    {
                        behaviours[b].StopAllCoroutines();
                    }
                }
            }

            for (int i = objetosTemporales.Count - 1; i >= 0; i--)
            {
                if (objetosTemporales[i] != null)
                {
                    Object.Destroy(objetosTemporales[i]);
                }
            }
            objetosTemporales.Clear();

            RobotAMR.LimpiarEstaticosTrafico();
            RelojSimuladorTurno.ReiniciarRelojTurno(0.0f);
            Time.timeScale = 1f;
        }

        private GameObject CrearObjeto(string nombre, Transform padre = null)
        {
            GameObject go = new GameObject(nombre);
            if (padre != null)
            {
                go.transform.SetParent(padre, false);
            }
            objetosTemporales.Add(go);
            return go;
        }

        private (GameObject raiz, Transform puntoAcople, Transform platAscensor, Transform slot, GameObject visualStock) CrearEstanteMock(
            string nombreEstante,
            string nombreSlot,
            Vector3 posicionBase)
        {
            GameObject raiz = CrearObjeto(nombreEstante);
            raiz.transform.position = posicionBase;

            GameObject ascensor = CrearObjeto("Ascensor_VLM", raiz.transform);
            ascensor.transform.localPosition = new Vector3(0f, 0f, -11.2f);

            GameObject plat = CrearObjeto("Plataforma_Ascensor", ascensor.transform);
            plat.transform.position = new Vector3(posicionBase.x, 0.45186f, ascensor.transform.position.z);

            GameObject rodillos = CrearObjeto("Estacion_Entrega_Rodillos", ascensor.transform);
            rodillos.transform.localPosition = new Vector3(0f, 0.25886f, -1.30f);

            GameObject acople = CrearObjeto("Punto_Acople_AMR", ascensor.transform);
            acople.transform.localPosition = new Vector3(0f, 0.25886f, -2.65f);

            GameObject nivel1 = CrearObjeto("Nivel_1", raiz.transform);
            GameObject slot = CrearObjeto(nombreSlot, nivel1.transform);
            slot.transform.position = new Vector3(posicionBase.x, 0.40f, posicionBase.z);

            GameObject visualStock = CrearObjeto("Pallet_Stock", slot.transform);
            return (raiz, acople.transform, plat.transform, slot.transform, visualStock);
        }

        [UnityTest]
        public IEnumerator CicloEntregaBasePlayMode_AsignaYRegistraEstibaSinErrores()
        {
            LogAssert.NoUnexpectedReceived();

            GameObject goTms = CrearObjeto("PM_Gestor_Muelles_TMS");
            ModuloDespachoTMS tms = goTms.AddComponent<ModuloDespachoTMS>();
            tms.muelleCamion01 = CrearObjeto("Muelle_Camion_01").transform;
            tms.muelleCamion02 = CrearObjeto("Muelle_Camion_02").transform;
            tms.muelleCamion03 = CrearObjeto("Muelle_Camion_03").transform;
            tms.ReiniciarEstadoMuelles();

            var estante = CrearEstanteMock("ASRS_Estante_01", "E1-P1-C1-F1", new Vector3(-36.20f, 0f, -16.80f));

            GameObject goEve = CrearObjeto("PM_RobotManagerEVE");
            RobotManagerEVE eve = goEve.AddComponent<RobotManagerEVE>();
            eve.gestorTMS = tms;
            eve.turnoIniciado = true;
            eve.ReiniciarContadoresIncidentesTurno();
            RelojSimuladorTurno.EstablecerHoraSimuladorInterno(1.0f);
            tms.OnEstibaConfirmadaEnCamion += (p, cam, slot) => eve.ConfirmarDescuentoSlotEntregado(p);

            eve.RegistrarInventarioLogico(new[]
            {
                ("E1-P1-C1-F1", "E1", estante.slot, estante.puntoAcople)
            });

            GameObject goAmr = CrearObjeto("PM_RobotAMR_01");
            RobotAMR amr = goAmr.AddComponent<RobotAMR>();
            amr.idRobot = "AMR-PM-01";
            amr.bateriaActual = 80.0f;
            amr.managerEVE = eve;

            Pedido pedido = new Pedido
            {
                id_pallet = "PAL-PM-001",
                nombre_producto = "Aguila Lata 330ml",
                codigo_sku = "AGU-RUB-330",
                peso_kg = 1000f,
                coordenada_bodega = "E1-P1-C1-F1"
            };
            Manifiesto lote = new Manifiesto
            {
                id_lote = "LOTE-PM-01",
                total_pallets = 1,
                peso_total_kg = 1000f,
                pedidos = new List<Pedido> { pedido }
            };

            eve.EvaluarIngestaAutonoma(lote);
            Assert.AreEqual(RobotManagerEVE.DecisionAdmisionSLA.Aprobado1AMR, eve.UltimaEvaluacionSLA.Decision);
            Assert.AreEqual(1, eve.palletsEnColaWMS);
            Assert.IsTrue(eve.TryObtenerEstadoSlot("E1-P1-C1-F1", out var estadoReservado));
            Assert.AreEqual(RobotManagerEVE.EstadoSlotInventario.ReservadoEnCola, estadoReservado);

            yield return null;

            amr.AsignarMision(pedido, estante.slot, 0);
            Assert.AreEqual(RobotAMR.EstadoRobot.En_Transito, amr.estadoActual);

            yield return null;

            eve.NotificarSlotExtraidoEnTransito(pedido, estante.slot);
            Assert.IsTrue(eve.TryObtenerEstadoSlot("E1-P1-C1-F1", out var estadoEnTransito));
            Assert.AreEqual(RobotManagerEVE.EstadoSlotInventario.EnTransito, estadoEnTransito);
            Assert.IsFalse(estante.visualStock.activeSelf);

            yield return null;

            Transform muelle = tms.ConsultarMuelleDestino(pedido, out int camion, out int slotLifo);
            Assert.IsNotNull(muelle);
            GameObject palletFisico = CrearObjeto("Pallet_Entregado_PM");
            tms.RegistrarEstibaEnCamion(camion, pedido, palletFisico, slotLifo, amr.idRobot);
            eve.ConfirmarEntregaExitosa(amr);

            yield return null;

            Assert.AreEqual(1, tms.ObtenerCantidadEstibasCamion(camion));
            Assert.AreEqual(1, eve.palletsCompletadosTurno);
            Assert.AreEqual(0, eve.palletsEnColaWMS);
            Assert.IsTrue(eve.TryObtenerEstadoSlot("E1-P1-C1-F1", out var estadoEntregado));
            Assert.AreEqual(RobotManagerEVE.EstadoSlotInventario.Entregado, estadoEntregado);
        }

        [UnityTest]
        [Ignore("Pendiente M3: rollback atómico de FSM y desparentado de dron")]
        public IEnumerator InterrupcionEnMitadDeManiobra_RollbackPlataformaYColaSinFantasmas()
        {
            var estante = CrearEstanteMock("ASRS_Estante_01", "E1-P1-C1-F1", new Vector3(-36.20f, 0f, -16.80f));
            float yInicialPlataforma = estante.platAscensor.position.y;

            GameObject goEve = CrearObjeto("PM_EVE_Rollback");
            RobotManagerEVE eve = goEve.AddComponent<RobotManagerEVE>();
            eve.turnoIniciado = true;
            eve.palletsEnColaWMS = 1;

            GameObject goAmr = CrearObjeto("PM_AMR_Rollback");
            RobotAMR amr = goAmr.AddComponent<RobotAMR>();
            amr.idRobot = "AMR-PM-RB";
            amr.bateriaActual = 80.0f;
            amr.managerEVE = eve;

            Pedido pedido = new Pedido
            {
                id_pallet = "PAL-PM-RB-01",
                nombre_producto = "Producto Rollback",
                codigo_sku = "SKU-RB-01",
                peso_kg = 1000f,
                coordenada_bodega = "E1-P1-C1-F1"
            };

            amr.AsignarMision(pedido, estante.slot, 0);
            yield return null;

            amr.AbortarMisionPorSeguridad();
            yield return null;

            Assert.AreEqual(yInicialPlataforma, estante.platAscensor.position.y, 1e-3f);
            Assert.IsFalse(amr.EnCorrutinaManiobraActiva);
            Assert.AreEqual(RobotAMR.EstadoRobot.Inactivo, amr.estadoActual);
            Assert.AreEqual(1, eve.palletsEnColaWMS);
        }

        [UnityTest]
        [Ignore("Pendiente M3: rollback atómico de FSM y desparentado de dron")]
        public IEnumerator ReinicioDuranteRescateDeDron_DesemparentaAMRLimpiamente()
        {
            GameObject goDron = CrearObjeto("PM_Dron_Rescate");
            DronMantenimiento dron = goDron.AddComponent<DronMantenimiento>();
            dron.posicionBaseTecho = new Vector3(0f, 10f, -15f);
            dron.transform.position = dron.posicionBaseTecho;

            GameObject goAmr = CrearObjeto("PM_AMR_Rescate");
            goAmr.transform.position = new Vector3(0f, 0.25886f, -15f);
            RobotAMR amr = goAmr.AddComponent<RobotAMR>();
            amr.idRobot = "AMR-PM-RESC";
            amr.ForzarApagadoCriticoBMS();

            Vector3 padDestino = new Vector3(10f, 0.25886f, -20f);
            dron.StartCoroutine(dron.EjecutarRescateAMRAbortado(amr, padDestino));

            float tiempo = 0f;
            while (!dron.tieneCargaAcoplada && tiempo < 8.0f)
            {
                tiempo += Time.deltaTime;
                yield return null;
            }

            Assert.IsTrue(dron.tieneCargaAcoplada, "El dron debería haber acoplado el AMR antes de reiniciar.");

            dron.ReiniciarBaseYEstado();
            yield return null;

            Assert.IsNull(amr.transform.parent);
            Assert.IsFalse(dron.ocupado);
        }

        [UnityTest]
        public IEnumerator SensorLiDARPlayMode_RaycastFisicoSobreObstaculoISO_DisparaParadaCat3()
        {
            int capaISO = LayerMask.NameToLayer("ObstaculoISO");
            Assert.GreaterOrEqual(capaISO, 0, "La capa 'ObstaculoISO' debe existir en TagManager.");

            GameObject goDron = CrearObjeto("PM_Dron_LiDAR");
            DronMantenimiento dron = goDron.AddComponent<DronMantenimiento>();
            dron.posicionBaseTecho = new Vector3(0f, 10f, -10f);

            GameObject goEve = CrearObjeto("PM_EVE_LiDAR");
            RobotManagerEVE eve = goEve.AddComponent<RobotManagerEVE>();
            eve.dronMantenimiento = dron;

            GameObject goRackLejano = CrearObjeto("PM_Rack_Lejano");
            goRackLejano.transform.position = new Vector3(0f, 0f, 20f);

            GameObject goAmr = CrearObjeto("PM_AMR_LiDAR");
            goAmr.transform.position = Vector3.zero;
            goAmr.transform.rotation = Quaternion.identity;
            RobotAMR amr = goAmr.AddComponent<RobotAMR>();
            amr.idRobot = "AMR-LIDAR-PM";
            amr.bateriaActual = 80.0f;
            amr.managerEVE = eve;
            amr.enabled = false;

            GameObject obstaculo = CrearObjeto("Obstaculo_ISO_PlayMode");
            obstaculo.layer = capaISO;
            obstaculo.transform.position = new Vector3(0f, 0.6f, 0.9f);
            BoxCollider col = obstaculo.AddComponent<BoxCollider>();
            col.isTrigger = false;
            col.size = new Vector3(1.0f, 1.2f, 0.4f);

            eve.obstaculoPasilloISO = obstaculo;

            Pedido pedido = new Pedido
            {
                id_pallet = "PAL-LIDAR-01",
                nombre_producto = "Aguila Lata",
                codigo_sku = "AGU-RUB-330",
                peso_kg = 1000f,
                coordenada_bodega = "P1-C1-F1"
            };

            amr.AsignarMision(pedido, goRackLejano.transform, 0);
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();

            Assert.IsFalse(amr.EnParadaSeguridadLiDAR);
            Assert.AreEqual(RobotAMR.EstadoRobot.En_Transito, amr.estadoActual);

            amr.ProcesarSensoresLiDAR();

            Assert.IsTrue(amr.EnParadaSeguridadLiDAR);
            Assert.AreEqual(RobotAMR.EstadoRobot.Interrumpido, amr.estadoActual);
            Assert.AreEqual(RobotAMR.EstadoRobot.En_Transito, amr.EstadoPrevioBloqueo);
        }
    }
}
