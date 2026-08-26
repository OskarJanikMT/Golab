using System.Collections.Generic;
using UnityEngine;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using Unity.Mathematics;
using Unity.VisualScripting;

public class LobbyTiles : MonoBehaviour
{
   
    public GameObject LobbyTilePrefab;
    public GameObject LobbyList;
    public List<Lobby> availableLobbies = new List<Lobby>();
    private bool isRefreshing = false;
    private float nextRefreshTime = 2f;
    public static LobbyTiles Instance;

    public void Awake()
    {
        Instance = this;
    }
    private async void Start()
    {

        try
        {
            await UnityServices.InitializeAsync();

            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }

            Debug.Log(
                "Gracz zalogowany, ID: " +
                AuthenticationService.Instance.PlayerId
            );

            await Refresh();
        }
        catch (System.Exception e)
        {
            Debug.LogException(e);
        }
    }
    public async void RefreshButton()
    {
        await Refresh();
    }
    public async System.Threading.Tasks.Task Refresh()
    {
        if (isRefreshing)
        {
            Debug.Log("Refresh już trwa");
            return;
        }

        if (Time.realtimeSinceStartup < nextRefreshTime)
        {
            Debug.Log("Za szybko! Poczekaj chwilę przed kolejnym odświeżeniem.");
            return;
        }

        isRefreshing = true;

        // Unity pozwala na 1 Query / sekundę
        nextRefreshTime = Time.realtimeSinceStartup + 1.2f;

        try
        {
            await RefreshLobbyList();
        }
        finally
        {
            isRefreshing = false;
        }
    }
    public async System.Threading.Tasks.Task RefreshLobbyList()
    {
        try
        {
            QueryLobbiesOptions options = new QueryLobbiesOptions
            {
                Count = 25,
                Filters = new List<QueryFilter> { 
                    new QueryFilter(field: QueryFilter.FieldOptions.AvailableSlots, op: QueryFilter.OpOptions.GT, value: "0") 
                },
                Order = new List<QueryOrder> {
                    new QueryOrder(asc: false, field: QueryOrder.FieldOptions.Created) 
                }
            }; 
            
            QueryResponse response = await LobbyService.Instance.QueryLobbiesAsync(options);

            availableLobbies = response.Results;
            
            foreach (Transform child in LobbyList.transform) {
                Destroy(child.gameObject);
            }
            foreach (Lobby lobby in availableLobbies) { 
                var _lobby = Instantiate(LobbyTilePrefab, new Vector3(0, 0, 0), quaternion.identity, LobbyList.transform);
                _lobby.gameObject.GetComponent<TileInput>().Init(lobby.Name, lobby.Players.Count, lobby.MaxPlayers, lobby.Id);
                Debug.Log($"Lobby: {lobby.Name} | Gracze: {lobby.Players.Count}/{lobby.MaxPlayers} | ID: {lobby.Id}");
            }
            Debug.Log("zaktualizowano liste, pokazano: " + availableLobbies.Count + " lobby");
        }

        catch (LobbyServiceException e) 
        {
            Debug.LogError(e); 
        }
    }

}
