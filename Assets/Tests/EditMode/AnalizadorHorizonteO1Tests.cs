using NUnit.Framework;

namespace ProyectoBodega.Tests.EditMode
{
    public class AnalizadorHorizonteO1Tests
    {
        [Test]
        public void CalcularProyeccionHorizonte_EscenarioAInicioTurno_1_5h()
        {
            var r = RobotManagerEVE.CalcularProyeccionHorizonte(50, 80.0f, 80.0f, 1.5f);
            float energiaEsperada = 50f * ModeloEnergiaKMP1500.EstimarConsumoCicloReferenciaPct(
                Pedido.PesoReferenciaBaseKg, ModeloCicloETA.DistanciaCicloReferenciaTramoM);

            Assert.AreEqual(RobotManagerEVE.EscenarioHorizonte.EscenarioA_InicioTurno, r.Escenario);
            Assert.AreEqual(6.5f, r.HorasRestantes, 1e-3f);
            Assert.AreEqual(50000f, r.PesoLoteKg, 1e-2f);
            Assert.AreEqual(energiaEsperada, r.EnergiaRequeridaSoC, 1e-2f);
            Assert.AreEqual(120.0f, r.EnergiaDisponibleSoC, 1e-2f);
            Assert.AreEqual(0f, r.DeficitSoC, 1e-2f);
            Assert.AreEqual(50, r.PedidosAbsorbibles);
            Assert.AreEqual(0, r.PedidosRezagados);
            Assert.AreEqual(0f, r.PorcentajeCarryOver, 1e-3f);
            Assert.AreEqual(1, r.AMRRequeridos);
        }

        [Test]
        public void CalcularProyeccionHorizonte_EscenarioBMadrugada_5_0h()
        {
            var r = RobotManagerEVE.CalcularProyeccionHorizonte(50, 80.0f, 80.0f, 5.0f);
            float energiaEsperada = 50f * ModeloEnergiaKMP1500.EstimarConsumoCicloReferenciaPct(
                Pedido.PesoReferenciaBaseKg, ModeloCicloETA.DistanciaCicloReferenciaTramoM);

            Assert.AreEqual(RobotManagerEVE.EscenarioHorizonte.EscenarioB_Madrugada, r.Escenario);
            Assert.AreEqual(3.0f, r.HorasRestantes, 1e-3f);
            Assert.AreEqual(50000f, r.PesoLoteKg, 1e-2f);
            Assert.AreEqual(energiaEsperada, r.EnergiaRequeridaSoC, 1e-2f);
            Assert.AreEqual(50, r.PedidosAbsorbibles);
            Assert.AreEqual(0, r.PedidosRezagados);
            Assert.AreEqual(0f, r.PorcentajeCarryOver, 1e-3f);
            Assert.AreEqual(2, r.AMRRequeridos);
        }

        [Test]
        public void CalcularProyeccionHorizonte_EscenarioCFinalTurno_7_5h()
        {
            var r = RobotManagerEVE.CalcularProyeccionHorizonte(50, 80.0f, 80.0f, 7.5f);

            Assert.AreEqual(RobotManagerEVE.EscenarioHorizonte.EscenarioC_FinalTurno, r.Escenario);
            Assert.AreEqual(0.5f, r.HorasRestantes, 1e-3f);
            Assert.AreEqual(16, r.PedidosAbsorbibles);
            Assert.AreEqual(34, r.PedidosRezagados);
            Assert.AreEqual(68f, r.PorcentajeCarryOver, 1e-2f);
            Assert.AreEqual(7, r.AMRRequeridos);
        }

        [Test]
        public void CalcularProyeccionHorizonte_FinalSinPiso05h_7_9h_YMasa1250Kg()
        {
            var rCierre = RobotManagerEVE.CalcularProyeccionHorizonte(50, 80.0f, 80.0f, 7.9f);

            Assert.AreEqual(RobotManagerEVE.EscenarioHorizonte.EscenarioC_FinalTurno, rCierre.Escenario);
            Assert.AreEqual(0.1f, rCierre.HorasRestantes, 1e-3f);
            Assert.AreEqual(3, rCierre.PedidosAbsorbibles);
            Assert.AreEqual(47, rCierre.PedidosRezagados);
            Assert.AreEqual(94f, rCierre.PorcentajeCarryOver, 1e-2f);
            Assert.AreEqual(31, rCierre.AMRRequeridos);

            var rBase = RobotManagerEVE.CalcularProyeccionHorizonte(50, 80.0f, 80.0f, 1.5f, 2, 1000f);
            var rPesado = RobotManagerEVE.CalcularProyeccionHorizonte(50, 80.0f, 80.0f, 1.5f, 2, 1250f);
            Assert.AreEqual(62500f, rPesado.PesoLoteKg, 1e-2f);
            Assert.Greater(rPesado.EnergiaRequeridaSoC, rBase.EnergiaRequeridaSoC);
        }
    }
}
