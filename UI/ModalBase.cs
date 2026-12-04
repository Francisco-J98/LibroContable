using Godot;
using LibroContable.Utils;

namespace LibroContable.UI;

/// <summary>
/// Comportamiento común de los tres modales: velo oscuro que bloquea la pantalla, ventana centrada con
/// estilo ejecutivo, apertura al frente y cierre con Esc (PC) o con el botón Atrás de Android.
/// Cada escena modal debe contener los nodos únicos <c>%Velo</c> (Panel) y <c>%Ventana</c> (PanelContainer).
/// </summary>
public partial class ModalBase : Control
{
    /// <summary>Se emite cada vez que el modal se cierra, por cualquier vía.</summary>
    public event Action? ModalCerrado;

    public bool EstaAbierto => Visible;

    protected PanelContainer Ventana { get; private set; } = null!;

    public override void _Ready()
    {
        Ventana = GetNode<PanelContainer>("%Ventana");
        GetNode<Panel>("%Velo").AddThemeStyleboxOverride("panel", Utilidades.CrearEstiloVeloModal());
        Ventana.AddThemeStyleboxOverride("panel", Utilidades.CrearEstiloModal());
        Ventana.CustomMinimumSize = new Vector2(Utilidades.Metricas.AnchoModal, 0);
        Hide();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Visible && @event.IsActionPressed("ui_cancel"))
        {
            CerrarModal();
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>Oculta el modal y notifica a quien lo abrió.</summary>
    public void CerrarModal()
    {
        if (!Visible)
        {
            return;
        }

        Hide();
        ModalCerrado?.Invoke();
    }

    /// <summary>Muestra el modal por encima del resto de la interfaz.</summary>
    protected void Mostrar()
    {
        MoveToFront();
        Show();
    }
}
