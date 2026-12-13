using OpenVCO.Client;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// The 0.70 offshore window dlgExitOffing ("Please choose": resource/UI/main/dlg/dlgExitOffing.xml, texture
    /// interface/exitOffing.tga). UILogic_Main dlgExitOffing.cpp [RE]: the server script ShowShortWay opens it, HideShortWay
    /// closes it; btnDock ("Go to the Dock") sends GoPort, btnHighSea ("Go to the Open Sea") sends LeaveGroup, btnClose
    /// only closes it. The server opens it while the ship is inside an exit of an offshore scene (vco-server-emulator
    /// ClientSession.SeaExits.cs). Without the 0.70 dialogs a plain window with the same two choices stands in.
    /// </summary>
    public sealed class ExitOffingPanel : UiPanel, IUiInit
    {
        public const string WindowName = "dlgExitOffing";

        public void Init()
        {
            // a new scene closes it (the server opens it again where it applies)
            Ui.SceneEntered += _ => Hide();
        }

        protected override VcoWindow Build()
        {
            var w = OpenXml(WindowName);
            if (w == null)
            {
                w = UiKit.Panel(WindowName, "Please choose", 160, 140, 363, 308);
                UiKit.Button(w.transform, 20, 50, 120, 26, "Go to the Dock", Dock, "btnDock");
                UiKit.Button(w.transform, 20, 88, 120, 26, "Go to the Open Sea", OpenSea, "btnHighSea");
                return w;
            }
            w.On("btnClose", Hide);
            w.On("btnDock", Dock);
            w.On("btnHighSea", OpenSea);
            return w;
        }

        void Dock() => Choose("GoPort");

        void OpenSea() => Choose("LeaveGroup");

        void Choose(string command)
        {
            Hide();
            Client?.Command(command);
        }
    }
}
