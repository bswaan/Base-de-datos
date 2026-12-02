
using MAJ_DB.Models.ViewModels;

namespace MAJ_DB.Services
{
    public class HealthScoreService
    {
        public decimal Calcular(ServidorOverviewViewModel servidor)
        {
            if (servidor.EstadoMonitoreo != "Conectado")
                return 0;

            decimal puntuacion = 0;

            // CPU: máximo 30 puntos.
            if (servidor.PorcentajeUsoCPU.HasValue)
            {
                decimal cpu = servidor.PorcentajeUsoCPU.Value;

                if (cpu <= 50)
                    puntuacion += 30;
                else if (cpu <= 70)
                    puntuacion += 20;
                else if (cpu <= 85)
                    puntuacion += 10;
            }

            // RAM: máximo 35 puntos.
            if (servidor.RAMTotalMB.HasValue &&
                servidor.RAMDisponibleMB.HasValue &&
                servidor.RAMTotalMB.Value > 0)
            {
                decimal porcentajeRAM =
                    (servidor.RAMDisponibleMB.Value /
                     servidor.RAMTotalMB.Value) * 100;

                if (porcentajeRAM >= 20)
                    puntuacion += 35;
                else if (porcentajeRAM >= 10)
                    puntuacion += 20;
                else if (porcentajeRAM >= 5)
                    puntuacion += 10;
            }

            // Almacenamiento: máximo 35 puntos.
            if (servidor.AlmacenamientoAsignadoMB.HasValue &&
                servidor.AlmacenamientoDisponibleMB.HasValue &&
                servidor.AlmacenamientoAsignadoMB.Value > 0)
            {
                decimal porcentajeAlmacenamiento =
                    (servidor.AlmacenamientoDisponibleMB.Value /
                     servidor.AlmacenamientoAsignadoMB.Value) * 100;

                if (porcentajeAlmacenamiento >= 20)
                    puntuacion += 35;
                else if (porcentajeAlmacenamiento >= 10)
                    puntuacion += 20;
                else if (porcentajeAlmacenamiento >= 5)
                    puntuacion += 10;
            }

            return puntuacion;
        }
    }
}
