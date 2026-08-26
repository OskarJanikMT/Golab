using UnityEngine;
using Unity.Services.Lobbies;
using UnityEngine.UI;
using TMPro;
using Unity.Services.Core;
using Unity.Services.Authentication;
using System.Threading.Tasks;
using Unity.Services.Lobbies.Models;


public class LobbyInput : MonoBehaviour
{
    public GameObject PlayerListPanel,SettingsPanel,ServerPanel;
    public TMP_Text TextIDCorner;
    public string lobbyid;
    public bool runningLobby = false;

    public void Init(string id)
    {
        LobbyController.Instance.StartHeartbeat();
        lobbyid = id;
        TextIDCorner.text = "id: " + id;
        PlayerList.Instance.PlayerListRefresh();

    }
    
}
