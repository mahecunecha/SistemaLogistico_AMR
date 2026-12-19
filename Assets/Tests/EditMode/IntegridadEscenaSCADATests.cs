using System;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProyectoBodega.Tests.EditMode
{
    public class IntegridadEscenaSCADATests
    {
        private const string RutaEscenaPrincipal = "Assets/_ProyectoBodega/Escenas/Bodega_TurnoNocturno.unity";

        private static void EjecutarSobreEscenaPrincipalAislada(Action accion)
        {
            SceneSetup[] setupPrevio = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                Scene escena = EditorSceneManager.OpenScene(RutaEscenaPrincipal, OpenSceneMode.Single);
                Assert.IsTrue(escena.IsValid() && escena.isLoaded, $"No se pudo cargar la escena '{RutaEscenaPrincipal}'.");
                Assert.AreEqual("Bodega_TurnoNocturno", escena.name);
                accion?.Invoke();
            }
            finally
            {
                if (setupPrevio != null && setupPrevio.Length > 0 && !string.IsNullOrEmpty(setupPrevio[0].path))
                {
                    EditorSceneManager.RestoreSceneManagerSetup(setupPrevio);
                }
            }
        }

        private static void ContarHijosPorNombre(
            Transform padre,
            out int muelle01,
            out int muelle02,
            out int muelle03,
            out int zonaCamion,
            out int sueloFalsoNavMesh)
        {
            muelle01 = 0;
            muelle02 = 0;
            muelle03 = 0;
            zonaCamion = 0;
            sueloFalsoNavMesh = 0;

            for (int i = 0; i < padre.childCount; i++)
            {
                string nombreHijo = padre.GetChild(i).name;
                if (nombreHijo == "Muelle_Camion_01") muelle01++;
                else if (nombreHijo == "Muelle_Camion_02") muelle02++;
                else if (nombreHijo == "Muelle_Camion_03") muelle03++;
                else if (nombreHijo == "Zona_Camion") zonaCamion++;
                else if (nombreHijo == "Suelo_Falso_NavMesh") sueloFalsoNavMesh++;
            }
        }

        [Test]
        public void GuardiaIntegridadSCADA_EscenaPrincipal_CeroErroresDeBlindaje()
        {
            EjecutarSobreEscenaPrincipalAislada(() =>
            {
                GuardiaIntegridadSCADA[] guardias = UnityEngine.Object.FindObjectsByType<GuardiaIntegridadSCADA>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None);

                Assert.AreEqual(1, guardias.Length, "Debe existir exactamente un GuardiaIntegridadSCADA en Bodega_TurnoNocturno.");
                Assert.IsTrue(guardias[0].gameObject.activeInHierarchy, "GuardiaIntegridadSCADA debe estar activo en la jerarquía.");

                GuardiaIntegridadSCADA.ResultadoAuditoriaSCADA resultado =
                    GuardiaIntegridadSCADA.EjecutarAuditoriaCompleta(emitirLogs: false);

                string detalleErrores = resultado.Errores.Count > 0
                    ? string.Join("\n", resultado.Errores)
                    : string.Empty;

                Assert.IsTrue(resultado.EstaSano, $"GuardiaIntegridadSCADA reportó fallos:\n{detalleErrores}");
                Assert.AreEqual(0, resultado.TotalFallos, detalleErrores);
                Assert.AreEqual(0, resultado.ArchivosJsonFaltantes, detalleErrores);
                Assert.AreEqual(0, resultado.ObjetosFaltantesODuplicados, detalleErrores);
                Assert.AreEqual(0, resultado.ReferenciasRotasONulas, detalleErrores);
                Assert.AreEqual(0, resultado.FallosInfraestructura, detalleErrores);
            });
        }

        [Test]
        public void TrailersYMuelles_SinDuplicadosYConReferenciasTMSIntactas()
        {
            EjecutarSobreEscenaPrincipalAislada(() =>
            {
                GameObject trailersRoot = GameObject.Find("Fabrica_Bodega/Asset/Trailers");
                Assert.IsNotNull(trailersRoot, "No se encontró 'Fabrica_Bodega/Asset/Trailers'.");

                Transform t1 = trailersRoot.transform.Find("Trailer01");
                Transform t2 = trailersRoot.transform.Find("Trailer 02");
                Transform t3 = trailersRoot.transform.Find("Trailer 03");
                Assert.IsNotNull(t1, "Falta Trailer01.");
                Assert.IsNotNull(t2, "Falta Trailer 02.");
                Assert.IsNotNull(t3, "Falta Trailer 03.");

                ContarHijosPorNombre(t1, out int t1m1, out int t1m2, out int t1m3, out int t1z, out int t1s);
                Assert.AreEqual(1, t1m1, "Trailer01 debe tener exactamente 1 Muelle_Camion_01.");
                Assert.AreEqual(0, t1m2, "Trailer01 no debe contener Muelle_Camion_02.");
                Assert.AreEqual(0, t1m3, "Trailer01 no debe contener Muelle_Camion_03.");
                Assert.AreEqual(1, t1z, "Trailer01 debe tener exactamente 1 Zona_Camion (0 duplicados).");
                Assert.AreEqual(1, t1s, "Trailer01 debe conservar Suelo_Falso_NavMesh.");

                ContarHijosPorNombre(t2, out int t2m1, out int t2m2, out int t2m3, out int t2z, out int t2s);
                Assert.AreEqual(0, t2m1, "Trailer 02 no debe contener Muelle_Camion_01.");
                Assert.AreEqual(1, t2m2, "Trailer 02 debe tener exactamente 1 Muelle_Camion_02.");
                Assert.AreEqual(0, t2m3, "Trailer 02 no debe contener Muelle_Camion_03.");
                Assert.AreEqual(0, t2z, "Trailer 02 no debe contener Zona_Camion duplicada.");
                Assert.AreEqual(1, t2s, "Trailer 02 debe conservar Suelo_Falso_NavMesh.");

                ContarHijosPorNombre(t3, out int t3m1, out int t3m2, out int t3m3, out int t3z, out int t3s);
                Assert.AreEqual(0, t3m1, "Trailer 03 no debe contener Muelle_Camion_01.");
                Assert.AreEqual(0, t3m2, "Trailer 03 no debe contener Muelle_Camion_02.");
                Assert.AreEqual(1, t3m3, "Trailer 03 debe tener exactamente 1 Muelle_Camion_03.");
                Assert.AreEqual(0, t3z, "Trailer 03 no debe contener Zona_Camion duplicada.");
                Assert.AreEqual(1, t3s, "Trailer 03 debe conservar Suelo_Falso_NavMesh.");

                GameObject goTms = GameObject.Find("Gestor_Muelles_TMS");
                Assert.IsNotNull(goTms, "Falta Gestor_Muelles_TMS.");
                ModuloDespachoTMS tms = goTms.GetComponent<ModuloDespachoTMS>();
                Assert.IsNotNull(tms, "Falta componente ModuloDespachoTMS en Gestor_Muelles_TMS.");

                Assert.IsNotNull(tms.muelleCamion01);
                Assert.IsNotNull(tms.muelleCamion02);
                Assert.IsNotNull(tms.muelleCamion03);
                Assert.IsTrue(tms.muelleCamion01.gameObject.activeInHierarchy);
                Assert.IsTrue(tms.muelleCamion02.gameObject.activeInHierarchy);
                Assert.IsTrue(tms.muelleCamion03.gameObject.activeInHierarchy);

                Assert.AreSame(t1.Find("Muelle_Camion_01"), tms.muelleCamion01);
                Assert.AreSame(t2.Find("Muelle_Camion_02"), tms.muelleCamion02);
                Assert.AreSame(t3.Find("Muelle_Camion_03"), tms.muelleCamion03);

                Assert.IsNull(GameObject.Find("Slider_Velocidad_AMR"), "Slider_Velocidad_AMR huérfano debe haberse retirado.");
                Assert.IsNull(GameObject.Find("Grupo_Velocidad_AMR"), "Grupo_Velocidad_AMR huérfano debe haberse retirado.");

                // Verificar vista de consulta de inventario M1 en DashboardUI
                GameObject goDash = GameObject.Find("UI_Dashboard_Corporativo");
                Assert.IsNotNull(goDash, "Falta UI_Dashboard_Corporativo.");
                DashboardUI dash = goDash.GetComponent<DashboardUI>();
                Assert.IsNotNull(dash, "Falta componente DashboardUI.");
                Assert.IsNotNull(dash.btnInventarioBodega, "Falta enlace btnInventarioBodega en DashboardUI.");
                Assert.IsNotNull(dash.panelInventarioBodega, "Falta enlace panelInventarioBodega en DashboardUI.");
                Assert.IsNotNull(dash.scrollInventarioBodega, "Falta enlace scrollInventarioBodega en DashboardUI.");
                Assert.IsNotNull(dash.contentInventarioBodega, "Falta enlace contentInventarioBodega en DashboardUI.");
                Assert.IsNotNull(dash.txtTituloInventarioBodega, "Falta enlace txtTituloInventarioBodega en DashboardUI.");
                Assert.IsNotNull(dash.txtResumenInventarioBodega, "Falta enlace txtResumenInventarioBodega en DashboardUI.");
                Assert.IsNotNull(dash.txtListadoInventarioBodega, "Falta enlace txtListadoInventarioBodega en DashboardUI.");
                Assert.IsNotNull(dash.btnCerrarInventarioBodega, "Falta enlace btnCerrarInventarioBodega en DashboardUI.");
                Assert.IsFalse(dash.panelInventarioBodega.activeSelf, "Panel_Inventario_Bodega debe iniciar cerrado.");
            });
        }
    }
}
