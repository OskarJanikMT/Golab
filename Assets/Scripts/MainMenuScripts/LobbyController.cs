using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;


public class LobbyController : MonoBehaviour
{
    [Header("Lobby UI")]
    public TMP_InputField LobbyName;
    public Toggle PrivateToggle;

    [Header("Lobby Settings")]
    public int MaxPlayers = 2;

    [Header("Panels")]
    public GameObject InformationModal;
    public GameObject MultiplayerPanel;
    public GameObject LobbyPanel;

    [Header("Lobby Data")]
    public string LobbyId;
    public Lobby CurrentLobby;

    public bool Joined = false;

    public static LobbyController Instance;


    private bool gameStarted = false;

    private int previousPlayerCount = -1;

    private bool watcherRunning = false;
    private bool heartbeatRunning = false;


    // =========================================================
    // AWAKE
    // =========================================================

    private void Awake()
    {
        // zabezpieczenie przed dwoma LobbyControllerami
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        DontDestroyOnLoad(gameObject);
    }


    // =========================================================
    // START
    // =========================================================

    private async void Start()
    {
        try
        {
            await InitializeServices();

            Debug.Log(
                "UGS gotowe. Player ID: " +
                AuthenticationService.Instance.PlayerId
            );
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
    }


    // =========================================================
    // UNITY SERVICES
    // =========================================================

    private async Task InitializeServices()
    {
        if (
            UnityServices.State !=
            ServicesInitializationState.Initialized
        )
        {
            await UnityServices.InitializeAsync();
        }

        if (!AuthenticationService.Instance.IsSignedIn)
        {
            await SignUpAnonymouslyAsync();
        }
    }


    private async Task SignUpAnonymouslyAsync()
    {
        try
        {
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance
                    .SignInAnonymouslyAsync();
            }

            Debug.Log(
                "Anonymous login succeeded. PlayerID: " +
                AuthenticationService.Instance.PlayerId
            );
        }
        catch (AuthenticationException ex)
        {
            ShowError(ex.ToString());
            Debug.LogException(ex);
        }
        catch (RequestFailedException ex)
        {
            ShowError(ex.ToString());
            Debug.LogException(ex);
        }
    }


    // =========================================================
    // CREATE BUTTON
    // =========================================================

    public void Create()
    {
        if (LobbyName == null)
        {
            Debug.LogError("LobbyName == null");
            return;
        }

        string lobbyName = LobbyName.text;

        if (
            lobbyName.Length >= 6 &&
            lobbyName.Length <= 32
        )
        {
            bool lobbyPrivate =
                PrivateToggle != null &&
                PrivateToggle.isOn;

            CreateLobby(
                lobbyName,
                lobbyPrivate
            );
        }
        else
        {
            ShowError(
                "Title lobby must have between 6-32 letters"
            );
        }
    }


    // =========================================================
    // CREATE LOBBY
    // =========================================================

    public async void CreateLobby(
        string lobbyName,
        bool lobbyPrivate
    )
    {
        try
        {
            await InitializeServices();

            string relayJoinCode =
                await StartHostWithRelay();

            if (string.IsNullOrEmpty(relayJoinCode))
            {
                ShowError(
                    "Nie udalo sie uruchomic hosta Relay."
                );

                return;
            }

            CreateLobbyOptions options =
                new CreateLobbyOptions
                {
                    IsPrivate = lobbyPrivate,

                    Data =
                        new Dictionary<string, DataObject>
                        {
                            {
                                "GameStarted",
                                new DataObject(
                                    DataObject.VisibilityOptions.Member,
                                    "false"
                                )
                            },
                            {
                                "RelayJoinCode",
                                new DataObject(
                                    DataObject.VisibilityOptions.Member,
                                    relayJoinCode
                                )
                            }
                        }
                };


            Lobby lobby =
                await LobbyService.Instance.CreateLobbyAsync(
                    lobbyName,
                    MaxPlayers,
                    options
                );


            SetCurrentLobby(lobby);


            Debug.Log(
                "Created Lobby ID: " +
                lobby.Id
            );


            if (LobbyPanel != null)
            {
                LobbyPanel.SetActive(true);

                LobbyInput lobbyInput =
                    LobbyPanel.GetComponent<LobbyInput>();

                if (lobbyInput != null)
                {
                    lobbyInput.runningLobby = true;

                    lobbyInput.Init(
                        lobby.Id
                    );
                }
            }


            if (MultiplayerPanel != null)
            {
                MultiplayerPanel.SetActive(false);
            }


            // host lobby wysyła heartbeat
            StartHeartbeat();

            // zaczynamy obserwować lobby
            StartLobbyWatcher();
        }
        catch (LobbyServiceException e)
        {
            ShowError(e.ToString());

            Debug.LogError(e);
        }
        catch (Exception e)
        {
            ShowError(e.ToString());

            Debug.LogException(e);
        }
    }


    // =========================================================
    // SET CURRENT LOBBY
    // =========================================================

    public void SetCurrentLobby(Lobby lobby)
    {
        if (lobby == null)
        {
            Debug.LogError(
                "Próba ustawienia pustego lobby."
            );

            return;
        }


        CurrentLobby = lobby;

        LobbyId = lobby.Id;

        Joined = true;

        gameStarted = false;


        previousPlayerCount =
            lobby.Players != null
                ? lobby.Players.Count
                : 0;


        UpdatePlayerListLocal();
    }


    // =========================================================
    // JOINED LOBBY
    // =========================================================

    public void OnJoinedLobby(Lobby lobby)
    {
        SetCurrentLobby(lobby);


        Debug.Log(
            "OnJoinedLobby | " +
            "Lobby: " + lobby.Id +
            " | HostID: " + lobby.HostId +
            " | PlayerID: " +
            AuthenticationService.Instance.PlayerId
        );


        StartLobbyWatcher();


        // tylko host lobby robi heartbeat
        if (
            AuthenticationService.Instance.PlayerId ==
            lobby.HostId
        )
        {
            StartHeartbeat();
        }
    }


    // =========================================================
    // CHECK HOST
    // =========================================================

    public bool IsHost()
    {
        if (CurrentLobby == null)
            return false;

        if (!AuthenticationService.Instance.IsSignedIn)
            return false;


        return
            AuthenticationService.Instance.PlayerId ==
            CurrentLobby.HostId;
    }


    // =========================================================
    // LOBBY WATCHER
    // =========================================================

    public async void StartLobbyWatcher()
    {
        if (watcherRunning)
        {
            Debug.Log(
                "Lobby watcher już działa."
            );

            return;
        }


        watcherRunning = true;


        try
        {
            while (
                !gameStarted &&
                Joined
            )
            {
                if (CurrentLobby == null)
                {
                    await Task.Delay(3000);

                    continue;
                }


                try
                {
                    // TYLKO JEDEN GetLobbyAsync
                    // NA JEDEN CYKL

                    CurrentLobby =
                        await LobbyService.Instance
                            .GetLobbyAsync(
                                CurrentLobby.Id
                            );


                    CheckLobbyStartLocal();

                    CheckLobbyPlayersCountLocal();
                }
                catch (LobbyServiceException e)
                {
                    Debug.LogError(
                        "Lobby watcher error:\n" +
                        e
                    );
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }


                // 1 request co 3 sekundy
                await Task.Delay(3000);
            }
        }
        finally
        {
            watcherRunning = false;
        }
    }


    // =========================================================
    // CHECK GAME START
    // =========================================================

    private void CheckLobbyStartLocal()
    {
        if (CurrentLobby == null)
            return;

        if (CurrentLobby.Data == null)
            return;

        if (
            !CurrentLobby.Data.ContainsKey(
                "GameStarted"
            )
        )
        {
            return;
        }


        string value =
            CurrentLobby.Data["GameStarted"].Value;


        if (value == "true")
        {
            gameStarted = true;


            Debug.Log(
                "GameStarted = true. " +
                "Czekam na zmianę sceny przez Netcode."
            );


            /*
             * WAŻNE:
             *
             * NIE ROBIMY TUTAJ:
             *
             * SceneManager.LoadScene(...)
             *
             * ANI:
             *
             * NetworkManager.Singleton
             *     .SceneManager.LoadScene(...)
             *
             *
             * CLIENT NIC NIE ŁADUJE.
             *
             * Scenę ładuje tylko server/host Netcode.
             */
        }
    }


    // =========================================================
    // CHECK PLAYER COUNT
    // =========================================================

    private void CheckLobbyPlayersCountLocal()
    {
        if (CurrentLobby == null)
            return;

        if (CurrentLobby.Players == null)
            return;


        int currentPlayerCount =
            CurrentLobby.Players.Count;


        if (
            currentPlayerCount !=
            previousPlayerCount
        )
        {
            Debug.Log(
                "Zmieniła się liczba graczy: " +
                previousPlayerCount +
                " -> " +
                currentPlayerCount
            );


            previousPlayerCount =
                currentPlayerCount;


            UpdatePlayerListLocal();
        }
    }


    // =========================================================
    // UPDATE PLAYER LIST LOCAL
    // =========================================================

    private void UpdatePlayerListLocal()
    {
        if (CurrentLobby == null)
            return;

        if (CurrentLobby.Players == null)
            return;


        List<string> playersIdInLobby =
            new List<string>();


        foreach (
            Player player
            in CurrentLobby.Players
        )
        {
            playersIdInLobby.Add(
                player.Id
            );


            playersIdInLobby.Add(
                player.Id ==
                CurrentLobby.HostId

                    ? "host"

                    : "Player"
            );
        }


        if (PlayerList.Instance != null)
        {
            PlayerList.Instance
                .UpadatePlayerList(
                    playersIdInLobby
                );
        }
    }


    // =========================================================
    // GET PLAYERS LIST
    // =========================================================

    public void getPlayersList()
    {
        // NIE ROBIMY GetLobbyAsync
        // korzystamy z CurrentLobby

        UpdatePlayerListLocal();
    }


    // =========================================================
    // START BUTTON
    // =========================================================

    public void StartBtn()
    {
        StartGame();
    }


    // =========================================================
    // START GAME
    // =========================================================

    public async void StartGame()
    {
        if (CurrentLobby == null)
        {
            Debug.LogError(
                "Brak CurrentLobby"
            );

            return;
        }


        if (
            !AuthenticationService.Instance
                .IsSignedIn
        )
        {
            Debug.LogError(
                "Gracz nie jest zalogowany"
            );

            return;
        }


        // sprawdzenie hosta LOBBY

        if (
            AuthenticationService.Instance.PlayerId !=
            CurrentLobby.HostId
        )
        {
            Debug.LogError(
                "Tylko host lobby może wystartować grę"
            );

            return;
        }


        // =====================================================
        // NETWORK MANAGER CHECK
        // =====================================================

        if (NetworkManager.Singleton == null)
        {
            Debug.LogError(
                "NetworkManager.Singleton == null!"
            );

            ShowError(
                "Brak NetworkManager."
            );

            return;
        }


        Debug.Log(
            "NETCODE STATUS | " +
            "Listening: " +
            NetworkManager.Singleton.IsListening +
            " | Host: " +
            NetworkManager.Singleton.IsHost +
            " | Server: " +
            NetworkManager.Singleton.IsServer +
            " | Client: " +
            NetworkManager.Singleton.IsClient
        );


        // NetworkManager musi być już uruchomiony

        if (!NetworkManager.Singleton.IsListening)
        {
            Debug.LogError(
                "NetworkManager nie jest uruchomiony! " +
                "Najpierw musisz uruchomić Host/Client " +
                "(np. przez Relay)."
            );

            ShowError(
                "Połączenie Netcode nie jest uruchomione."
            );

            return;
        }


        // host Unity Lobby musi być też
        // serverem/hostem Netcode

        if (!NetworkManager.Singleton.IsServer)
        {
            Debug.LogError(
                "Jesteś hostem Lobby, " +
                "ale NIE jesteś serwerem Netcode!"
            );

            ShowError(
                "Host Lobby nie jest hostem Netcode."
            );

            return;
        }


        if (
            !NetworkManager.Singleton
                .NetworkConfig
                .EnableSceneManagement
        )
        {
            Debug.LogError(
                "Enable Scene Management jest wyłączone " +
                "w NetworkManager!"
            );

            ShowError(
                "Włącz Enable Scene Management " +
                "w NetworkManager."
            );

            return;
        }


        // =====================================================
        // LOAD GAME SCENE
        // =====================================================

        try
        {
            Debug.Log(
                "HOST rozpoczyna sieciowe " +
                "ładowanie sceny Game..."
            );


            SceneEventProgressStatus status =
                NetworkManager.Singleton
                    .SceneManager
                    .LoadScene(
                        "Game",
                        LoadSceneMode.Single
                    );


            Debug.Log(
                "Network Scene Load status: " +
                status
            );


            // Jeśli scena NIE zaczęła się ładować

            if (
                status !=
                SceneEventProgressStatus.Started
            )
            {
                Debug.LogError(
                    "Nie udało się rozpocząć " +
                    "sieciowego ładowania sceny. " +
                    "Status: " +
                    status
                );

                ShowError(
                    "Nie udało się załadować sceny: " +
                    status
                );

                return;
            }


            // =================================================
            // SCENE LOAD STARTED
            // =================================================

            gameStarted = true;


            Debug.Log(
                "Sieciowe ładowanie Game rozpoczęte."
            );


            // Informacja dla Unity Lobby.
            //
            // NIE służy już do ładowania sceny.
            // Netcode robi synchronizację sceny.

            try
            {
                CurrentLobby =
                    await LobbyService.Instance
                        .UpdateLobbyAsync(
                            CurrentLobby.Id,
                            new UpdateLobbyOptions
                            {
                                Data =
                                    new Dictionary<
                                        string,
                                        DataObject
                                    >
                                    {
                                        {
                                            "GameStarted",
                                            new DataObject(
                                                DataObject
                                                    .VisibilityOptions
                                                    .Member,
                                                "true"
                                            )
                                        }
                                    }
                            }
                        );


                Debug.Log(
                    "GameStarted zapisane w Lobby."
                );
            }
            catch (LobbyServiceException e)
            {
                // Scena już jest ładowana przez Netcode.
                // Nie zatrzymujemy gry tylko dlatego,
                // że update Lobby się nie udał.

                Debug.LogWarning(
                    "Scena jest już ładowana, " +
                    "ale nie udało się ustawić " +
                    "GameStarted w Lobby:\n" +
                    e
                );
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e);

            ShowError(
                "Błąd podczas uruchamiania gry:\n" +
                e.Message
            );
        }
    }


    // =========================================================
    // HEARTBEAT
    // =========================================================

    public async void StartHeartbeat()
    {
        if (heartbeatRunning)
            return;


        if (CurrentLobby == null)
            return;


        // tylko host Unity Lobby
        if (
            AuthenticationService.Instance.PlayerId !=
            CurrentLobby.HostId
        )
        {
            return;
        }


        heartbeatRunning = true;


        try
        {
            while (
                CurrentLobby != null &&
                Joined &&
                !gameStarted
            )
            {
                try
                {
                    await LobbyService.Instance
                        .SendHeartbeatPingAsync(
                            CurrentLobby.Id
                        );
                }
                catch (LobbyServiceException e)
                {
                    Debug.LogError(
                        "Heartbeat error:\n" +
                        e
                    );
                }


                await Task.Delay(15000);
            }
        }
        finally
        {
            heartbeatRunning = false;
        }
    }


    // =========================================================
    // OPTIONAL MANUAL UPDATE
    // =========================================================

    public async Task UpdateLobbyData()
    {
        if (CurrentLobby == null)
            return;


        try
        {
            CurrentLobby =
                await LobbyService.Instance
                    .GetLobbyAsync(
                        CurrentLobby.Id
                    );
        }
        catch (LobbyServiceException e)
        {
            Debug.LogError(e);
        }
    }


    // =========================================================
    // STOP LOBBY
    // =========================================================

    public void StopLobbyLoops()
    {
        Joined = false;

        gameStarted = false;

        CurrentLobby = null;

        LobbyId = null;

        previousPlayerCount = -1;
    }


    // =========================================================
    // ERROR UI
    // =========================================================

    private void ShowError(
        string message
    )
    {
        if (InformationModal == null)
        {
            Debug.LogError(message);

            return;
        }


        ModalPanel modal =
            InformationModal
                .GetComponent<ModalPanel>();


        if (modal != null)
        {
            modal.showModalPanel(
                message
            );
        }
        else
        {
            Debug.LogError(message);
        }
    }

    private async Task<string> StartHostWithRelay()
    {
        try
        {
            if (NetworkManager.Singleton == null)
            {
                Debug.LogError("Brak NetworkManager!");
                return null;
            }

            // MaxPlayers zawiera hosta,
            // Relay oczekuje liczby klientów.
            int maxConnections = MaxPlayers - 1;

            var allocation =
                await RelayService.Instance.CreateAllocationAsync(
                    maxConnections
                );

            string joinCode =
                await RelayService.Instance.GetJoinCodeAsync(
                    allocation.AllocationId
                );

            UnityTransport transport =
                NetworkManager.Singleton.GetComponent<UnityTransport>();

            if (transport == null)
            {
                Debug.LogError(
                    "NetworkManager nie posiada UnityTransport!"
                );

                return null;
            }

            transport.SetRelayServerData(
                AllocationUtils.ToRelayServerData(
                    allocation,
                    "dtls"
                )
            );

            bool started =
                NetworkManager.Singleton.StartHost();

            if (!started)
            {
                Debug.LogError(
                    "Nie udało się uruchomić NetworkManager jako Host."
                );

                return null;
            }

            Debug.Log(
                "NETCODE HOST URUCHOMIONY | Relay code: " +
                joinCode
            );

            return joinCode;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            return null;
        }
    }
    public async Task<bool> StartClientWithRelay(
    string joinCode
)
    {
        try
        {
            if (NetworkManager.Singleton == null)
            {
                Debug.LogError("Brak NetworkManager!");
                return false;
            }

            if (string.IsNullOrEmpty(joinCode))
            {
                Debug.LogError("Relay join code jest pusty!");
                return false;
            }

            var allocation =
                await RelayService.Instance.JoinAllocationAsync(
                    joinCode
                );

            UnityTransport transport =
                NetworkManager.Singleton.GetComponent<UnityTransport>();

            if (transport == null)
            {
                Debug.LogError(
                    "NetworkManager nie posiada UnityTransport!"
                );

                return false;
            }

            transport.SetRelayServerData(
                AllocationUtils.ToRelayServerData(
                    allocation,
                    "dtls"
                )
            );

            bool started =
                NetworkManager.Singleton.StartClient();

            Debug.Log(
                "StartClient: " + started
            );

            return started;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            return false;
        }
    }
    // =========================================================
    // DESTROY
    // =========================================================

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }
}
