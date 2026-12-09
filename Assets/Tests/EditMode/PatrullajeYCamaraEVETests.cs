using System.Collections.Generic;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEngine;

namespace ProyectoBodega.Tests.EditMode
{
    public class PatrullajeYCamaraEVETests
    {
        private readonly List<GameObject> objetosTemporales = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = objetosTemporales.Count - 1; i >= 0; i--)
            {
                if (objetosTemporales[i] != null)
                {
                    Object.DestroyImmediate(objetosTemporales[i]);
                }
            }
            objetosTemporales.Clear();
        }

        private GameObject CrearObjetoTemporal(string nombre)
        {
            GameObject go = new GameObject(nombre);
            objetosTemporales.Add(go);
            return go;
        }

        private static void AssertDentroDeAABB(Vector3 pos, string contexto)
        {
            Assert.GreaterOrEqual(pos.x, RobotManagerEVE.LimiteXMin - 1e-4f, contexto);
            Assert.LessOrEqual(pos.x, RobotManagerEVE.LimiteXMax + 1e-4f, contexto);
            Assert.GreaterOrEqual(pos.y, RobotManagerEVE.AltitudMin - 1e-4f, contexto);
            Assert.LessOrEqual(pos.y, RobotManagerEVE.AltitudMax + 1e-4f, contexto);
            Assert.GreaterOrEqual(pos.z, RobotManagerEVE.LimiteZMin - 1e-4f, contexto);
            Assert.LessOrEqual(pos.z, RobotManagerEVE.LimiteZMax + 1e-4f, contexto);
        }

        private static void AssertSobrePerimetroRielLimpio(Vector3 pos, string contexto)
        {
            Assert.AreEqual(RobotManagerEVE.RielAltitudNominal, pos.y, 1e-3f, contexto);
            Assert.GreaterOrEqual(pos.x, RobotManagerEVE.RielXMin - 1e-3f, contexto);
            Assert.LessOrEqual(pos.x, RobotManagerEVE.RielXMax + 1e-3f, contexto);
            Assert.GreaterOrEqual(pos.z, RobotManagerEVE.RielZMin - 1e-3f, contexto);
            Assert.LessOrEqual(pos.z, RobotManagerEVE.RielZMax + 1e-3f, contexto);

            bool sobreBordeX = Mathf.Abs(pos.x - RobotManagerEVE.RielXMin) < 1e-3f ||
                               Mathf.Abs(pos.x - RobotManagerEVE.RielXMax) < 1e-3f;
            bool sobreBordeZ = Mathf.Abs(pos.z - RobotManagerEVE.RielZMin) < 1e-3f ||
                               Mathf.Abs(pos.z - RobotManagerEVE.RielZMax) < 1e-3f;
            Assert.IsTrue(sobreBordeX || sobreBordeZ, $"Fuera del perímetro del riel ({contexto}): {pos}");

            // Verifica gálibo frente a muros de muelles (X >= 15.26)
            Assert.Less(pos.x, 15.0f, $"Posible interferencia con muros de muelles ({contexto}): {pos}");
        }

        [Test]
        public void ProyeccionRielYLimitesAABB_MantieneEVESobreEstanteriasE1AE8SinColisiones()
        {
            Vector3[] puntosPrueba = new Vector3[]
            {
                // Centros aproximados de las 8 estanterías E1..E8
                new Vector3(-36.2f, 0f, -16.8f),  // E1
                new Vector3(-21.2f, 0f, -16.8f),  // E2
                new Vector3(-6.2f,  0f, -16.8f),  // E3
                new Vector3(8.8f,   0f, -16.8f),  // E4
                new Vector3(-36.2f, 0f, -48.95f), // E5
                new Vector3(-21.2f, 0f, -48.95f), // E6
                new Vector3(-6.2f,  0f, -48.95f), // E7
                new Vector3(8.8f,   0f, -48.95f), // E8
                // Zona muelles / camiones y puntos extremos fuera de bodega
                new Vector3(40.0f,  0f, -2.0f),
                new Vector3(-100f,  2f, -200f),
                new Vector3(100f,   25f, 50f)
            };

            for (int i = 0; i < puntosPrueba.Length; i++)
            {
                Vector3 proyectado = RobotManagerEVE.ProyectarPuntoSobrePerimetroRiel(puntosPrueba[i], out float s);
                AssertSobrePerimetroRielLimpio(proyectado, $"PuntoPrueba[{i}]={puntosPrueba[i]}");
                AssertDentroDeAABB(proyectado, $"PuntoPrueba[{i}]");

                Vector3 evaluado = RobotManagerEVE.EvaluarPosicionEnPerimetroRiel(s);
                Assert.Less(Vector3.Distance(proyectado, evaluado), 1e-3f, $"Consistencia s={s}");

                Vector3 acotado = RobotManagerEVE.AcotarPosicionAABB(puntosPrueba[i]);
                AssertDentroDeAABB(acotado, $"AcotarAABB[{i}]");
            }
        }

        [Test]
        public void AcompanamientoFlujoPedidos_RespetaZonaMuertaYReiniciarTurnoReseteaPosicion()
        {
            GameObject goEve = CrearObjetoTemporal("Test_RobotManagerEVE_Riel");
            goEve.transform.position = new Vector3(-26.5f, 9.50f, -10.0f);
            RobotManagerEVE eve = goEve.AddComponent<RobotManagerEVE>();
            eve.velocidadVuelo = 5.0f;

            GameObject goAmr = CrearObjetoTemporal("Test_RobotAMR_Flujo");
            goAmr.transform.position = new Vector3(8.8f, 0f, -48.95f); // E8
            RobotAMR amr = goAmr.AddComponent<RobotAMR>();
            amr.estadoActual = RobotAMR.EstadoRobot.En_Transito;

            eve.robotAMR_01 = amr;
            eve.robotEjecutor = amr;

            // Avance progresivo por el riel acompañando al pedido hacia E8 (proyección ~ (11.0, 9.50, -48.95))
            for (int i = 0; i < 40; i++)
            {
                eve.ActualizarMovimientoRiel(0.5f);
                AssertSobrePerimetroRielLimpio(eve.transform.position, $"PasoAcompanamiento[{i}]");
                AssertDentroDeAABB(eve.transform.position, $"PasoAcompanamiento[{i}]");
            }

            Vector3 posEstabilizada = eve.transform.position;
            Assert.Less(Vector3.Distance(posEstabilizada, new Vector3(11.0f, 9.50f, -48.95f)), 0.5f);

            // Micro-desplazamiento dentro de zona muerta (< 2.0 m) no debe generar tirones
            goAmr.transform.position = new Vector3(8.8f, 0f, -47.95f); // 1.0 m en riel
            eve.ActualizarMovimientoRiel(0.25f);
            Assert.Less(Vector3.Distance(eve.transform.position, posEstabilizada), 1e-3f);

            // Al pasar a Standby (Inactivo), retoma patrullaje cíclico limpio por el riel
            amr.estadoActual = RobotAMR.EstadoRobot.Inactivo;
            eve.ActualizarMovimientoRiel(1.0f);
            Assert.Greater(Vector3.Distance(eve.transform.position, posEstabilizada), 2.0f);
            AssertSobrePerimetroRielLimpio(eve.transform.position, "PatrullajeStandby");

            // Reinicio de posición y riel al punto inicial WP_0
            eve.ReiniciarPosicionYRielEVE();
            Assert.Less(Vector3.Distance(eve.transform.position, new Vector3(-26.5f, 9.50f, -10.0f)), 1e-3f);
            Assert.AreEqual(0, eve.IndiceWaypointActual);
        }

        [Test]
        public void SeleccionarVistaEVEInferior_ActivaModoManualSinRoboDeFocoYRespetaEmergencia()
        {
            GameObject goEve = CrearObjetoTemporal("Test_EVE_Cam");
            goEve.transform.position = new Vector3(-26.5f, 9.50f, -10.0f);
            RobotManagerEVE eve = goEve.AddComponent<RobotManagerEVE>();

            GameObject goFoco = CrearObjetoTemporal("Test_Foco_Ojos_EVE");
            goFoco.transform.position = new Vector3(-26.5f, 1.50f, -18.0f);

            GameObject goAmr = CrearObjetoTemporal("Test_AMR_Cam");
            goAmr.transform.position = new Vector3(0f, 0f, -20f);
            RobotAMR amr = goAmr.AddComponent<RobotAMR>();
            amr.idRobot = "AMR-01";
            amr.estadoActual = RobotAMR.EstadoRobot.Inactivo;

            CinemachineCamera vcam1 = CrearObjetoTemporal("Test_VCam1").AddComponent<CinemachineCamera>();
            CinemachineCamera vcam2 = CrearObjetoTemporal("Test_VCam2").AddComponent<CinemachineCamera>();
            vcam2.gameObject.AddComponent<CinemachineFollow>();
            vcam2.gameObject.AddComponent<CinemachineRotationComposer>();

            CinemachineCamera vcam3 = CrearObjetoTemporal("Test_VCam3").AddComponent<CinemachineCamera>();
            CinemachineCamera vcam4 = CrearObjetoTemporal("Test_VCam4").AddComponent<CinemachineCamera>();
            CinemachineCamera vcam5 = CrearObjetoTemporal("Test_VCam5_Inferior").AddComponent<CinemachineCamera>();
            CinemachineFollow follow5 = vcam5.gameObject.AddComponent<CinemachineFollow>();
            CinemachineRotationComposer composer5 = vcam5.gameObject.AddComponent<CinemachineRotationComposer>();

            DirectorCinematico director = CrearObjetoTemporal("Test_Director").AddComponent<DirectorCinematico>();
            director.managerEVE = eve;
            director.robotAMR = amr;
            director.vcam1_Menu = vcam1;
            director.vcam2_EVE = vcam2;
            director.vcam3_AMR_Hombro = vcam3;
            director.vcam4_Emergencia = vcam4;
            director.vcam5_EVE_Inferior = vcam5;
            director.focoOjosEVE = goFoco.transform;
            director.SuscribirFlota(true);

            director.SeleccionarVistaEVEInferior();

            Assert.IsTrue(director.modoCamaraManual);
            Assert.AreEqual(DirectorCinematico.ModoVistaCamara.EveInferior, director.vistaActual);
            Assert.AreEqual("EVE [Ojos / Inferior]", director.ObtenerEtiquetaVistaActiva());
            Assert.AreEqual(20, vcam5.Priority.Value);
            Assert.AreEqual(0, vcam1.Priority.Value);
            Assert.AreEqual(0, vcam2.Priority.Value);
            Assert.AreEqual(0, vcam3.Priority.Value);
            Assert.AreEqual(0, vcam4.Priority.Value);
            Assert.IsNull(director.ObtenerAMREnfocadoActual());
            Assert.AreEqual(eve.transform, vcam5.Target.TrackingTarget);
            Assert.AreEqual(goFoco.transform, vcam5.Target.LookAtTarget);
            Assert.AreEqual(new Vector3(0.0f, -0.38f, 0.20f), follow5.FollowOffset);
            Assert.AreEqual(new Vector2(0.65f, 0.65f), composer5.Damping);

            // Eventos operativos de AMR NO deben robar el foco cuando modoCamaraManual está activo
            amr.estadoActual = RobotAMR.EstadoRobot.En_Transito;
            director.EvaluarEstadoAMR(amr, RobotAMR.EstadoRobot.En_Transito);
            amr.estadoActual = RobotAMR.EstadoRobot.Transportando;
            director.EvaluarEstadoAMR(amr, RobotAMR.EstadoRobot.Transportando);

            Assert.IsTrue(director.modoCamaraManual);
            Assert.AreEqual(DirectorCinematico.ModoVistaCamara.EveInferior, director.vistaActual);
            Assert.AreEqual(20, vcam5.Priority.Value);
            Assert.AreEqual(0, vcam3.Priority.Value);

            // Ante incidente crítico cede temporalmente a VCam4_Emergencia y luego restaura EveInferior
            director.EnfocarIncidenteCritico(amr.transform);
            Assert.AreEqual(30, vcam4.Priority.Value);
            Assert.AreEqual(0, vcam5.Priority.Value);

            director.LiberarFocoIncidente();
            Assert.AreEqual(DirectorCinematico.ModoVistaCamara.EveInferior, director.vistaActual);
            Assert.IsTrue(director.modoCamaraManual);
            Assert.AreEqual(20, vcam5.Priority.Value);
            Assert.AreEqual(0, vcam4.Priority.Value);
        }
    }
}
