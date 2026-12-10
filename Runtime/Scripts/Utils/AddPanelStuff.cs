using System;
using UnityEngine;
using UnityEngine.UIElements;

public class AddPanelStuff : MonoBehaviour
{
    [SerializeField] private UIDocument uIDocument;

    private PanelRaycaster _raycaster;

    /// <summary>
    /// Fired when a UITK panel's runtime panel becomes ready. Subscribers receive the IPanel.
    /// Used by UIInputLock to auto-register panels for text field focus monitoring and by
    /// VirtualKeyboard to auto-wire TextFields.
    /// </summary>
    public static event Action<IPanel> PanelReady;

    /// <summary>
    /// Announce a panel that was bound manually (without an AddPanelStuff component),
    /// e.g. the Greenfield menu, so PanelReady subscribers still hear about it.
    /// </summary>
    public static void NotifyPanelReady(IPanel panel) => PanelReady?.Invoke(panel);

    /// <summary>
    /// Fired when a panel announced with <see cref="PanelReady"/> goes: its AddPanelStuff is destroyed (the panel's
    /// object, or BSUIPanel's teardown), or the document moved to a new panel (a wake), which is announced next.
    /// Subscribers that keep panels drop it here: a panel kept after it went holds its whole visual tree, and
    /// UIInputLock kept every world panel ever announced (Quest, 2026-12-10: 15 panels per reload of a snippet world).
    /// </summary>
    public static event Action<IPanel> PanelGone;

    /// <summary>The counterpart of <see cref="NotifyPanelReady"/> for a panel bound manually.</summary>
    public static void NotifyPanelGone(IPanel panel)
    {
        if (panel != null) PanelGone?.Invoke(panel);
    }

    // The panel this component last announced, so its going can be announced too.
    private IPanel _announced;

    void Start()
    {
        Invoke(nameof(WaitForRuntimePanel), 1f);
    }

    void OnDestroy()
    {
        CancelInvoke();
        var gone = _announced;
        _announced = null;
        NotifyPanelGone(gone);
    }

    public void Reset()
    {
        WaitForRuntimePanel();
    }

    private void WaitForRuntimePanel()
    {
        if (uIDocument == null)
            uIDocument = GetComponent<UIDocument>();

        if (uIDocument.runtimePanel == null)
        {
            Invoke(nameof(WaitForRuntimePanel), 0.5f);
            return;
        }

        if (uIDocument != null)
        {
            _raycaster = GetComponent<PanelRaycaster>();
            if (_raycaster != null)
            {
                _raycaster.panel = uIDocument.runtimePanel;
            }

            var eventHandler = GetComponent<PanelEventHandler>();
            if (eventHandler != null)
            {
                eventHandler.panel = uIDocument.runtimePanel;
            }

            uIDocument.runtimePanel.selectableGameObject = gameObject;

            var panel = uIDocument.runtimePanel;
            if (_announced != null && _announced != panel)
            {
                NotifyPanelGone(_announced); // the document's old panel (before a wake) is gone
            }
            _announced = panel;
            PanelReady?.Invoke(panel);
        }
    }
}
