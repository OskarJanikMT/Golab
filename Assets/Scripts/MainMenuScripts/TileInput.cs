using TMPro;
using UnityEngine;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;

public class TileInput : MonoBehaviour
{
    public string lobbyid;

    public TMP_Text LobbyName;
    public TMP_Text PlayersQuantity;

    public GameObject messagePanel;
    public GameObject LobbyPanel;
    public GameObject MainMenuPanel;

    private bool isConnectingToLobby = false;

    public void Start()
    {
        GameObject messageObject =
            GameObject.FindGameObjectWithTag("MessagePanel");

        GameObject lobbyObject =
            GameObject.FindGameObjectWithTag("LobbyPanel");

        GameObject mainMenuObject =
            GameObject.FindGameObjectWithTag("MainMenuPanel");

        if (messageObject != null)
            messagePanel = messageObject;

        if (lobbyObject != null)
            LobbyPanel = lobbyObject;

        if (mainMenuObject != null)
            MainMenuPanel = mainMenuObject;
    }

    public void Init(
        string name,
        int playersCount,
        int maxPlayersCount,
        string id
    )
    {
        Debug.Log("Init lobby: " + id);

        lobbyid = id;

        LobbyName.text = name;

        PlayersQuantity.text =
            playersCount +
            " / " +
            maxPlayersCount +
            " Players";
    }

    public async void JoinToLobby()
    {
        if (isConnectingToLobby)
            return;

        if (string.IsNullOrEmpty(lobbyid))
        {
            Debug.LogError("Lobby ID jest puste!");
            return;
        }

        isConnectingToLobby = true;

        try
        {
            Debug.Log("Proba dolaczenia do lobby: " + lobbyid);

            Lobby lobby =
                await LobbyService.Instance.JoinLobbyByIdAsync(
                    lobbyid
                );

            Debug.Log(
                $"Dolaczono do lobby: {lobby.Name} | ID: {lobby.Id}"
            );

            if (
                lobby.Data == null ||
                !lobby.Data.ContainsKey("RelayJoinCode")
            )
            {
                ShowMessage("Lobby nie zawiera RelayJoinCode.");
                return;
            }

            string relayJoinCode =
                lobby.Data["RelayJoinCode"].Value;

            bool clientStarted =
                await LobbyController.Instance
                    .StartClientWithRelay(
                        relayJoinCode
                    );

            if (!clientStarted)
            {
                ShowMessage(
                    "Nie udalo sie uruchomic klienta Netcode."
                );
                return;
            }

            LobbyController.Instance.OnJoinedLobby(lobby);

            if (LobbyPanel != null)
            {
                LobbyPanel.SetActive(true);

                LobbyInput lobbyInput =
                    LobbyPanel.GetComponent<LobbyInput>();

                if (lobbyInput != null)
                {
                    lobbyInput.Init(lobby.Id);
                }
            }

            if (MainMenuPanel != null)
            {
                MainMenuPanel.SetActive(false);
            }
        }
        catch (LobbyServiceException e)
        {
            Debug.LogError(
                $"Nie udalo sie dolaczyc: {e}"
            );

            ShowMessage(
                "Nie udalo sie dolaczyc: " +
                e.Message
            );
        }
        finally
        {
            isConnectingToLobby = false;
        }
    }

    private void ShowMessage(string message)
    {
        if (messagePanel == null)
            return;

        ModalPanel modal =
            messagePanel.GetComponent<ModalPanel>();

        if (modal != null)
        {
            modal.showModalPanel(message);
        }
    }
}
