using System;
using UnityEngine;

/// <summary>
/// Frontera mínima desacoplada M4 (WMS/AMR) -> M5 (Despacho y Muelles TMS).
/// </summary>
public interface IReceptorMuelleM5
{
    event Action<Pedido, int, int> OnEstibaConfirmadaEnCamion;
    event Action OnMuellesDisponiblesNuevamente;
    event Action<int, bool, string> OnEstadoClausuraMuelleCambiado;

    bool TieneAlgunMuelleAbierto();
    bool EstaMuelleAbiertoParaEntrega(int numeroCamion);
    bool TodosLosMuellesClausuradosPorIncidente();
    bool TieneAlgunMuelleOperativoSinBloqueoHumano();
    bool TieneAlgunMuelleClausuradoOEnInspeccion(out int primerMuelleAfectado);

    Transform ConsultarMuelleDestino(Pedido pedido, out int numeroCamion, out int slotLIFOProyectado);
    Transform ReasignarMuelleAbierto(Pedido pedido, int numeroCamionAnterior, int slotAnterior, out int nuevoCamion, out int nuevoSlot);
    void CancelarReservaSlot(int numeroCamion, int slotReservado);
    int ObtenerSlotLIFOProyectado(int numeroCamion);
    Vector3 ObtenerCoordenadaSlotLIFO(int numeroCamion, int slotLIFOProyectado);

    void RegistrarEstibaEnCamion(
        int numeroCamion,
        Pedido pedido,
        GameObject palletFisico,
        int slotAsignado = 0,
        string idRobot = "",
        string idLote = "",
        string horaDespachoTurno = "",
        float tiempoCicloRealSeg = 0f,
        float tiempoEsperaCicloSeg = 0f,
        float bateriaAlEntregarPct = 0f,
        float eficienciaAlEntregarPct = 0f);

    int ClausurarMuellePorIncidenteAMR(int numeroCamionBloqueado, string motivo, out int siguienteCamionOperativo);
    bool ConfirmarDespejeHumanoMuelle(int numeroCamion = 0);
    void ReiniciarEstadoMuelles();
}
