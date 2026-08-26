using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

public class PlayerList : MonoBehaviour
    {
    public Transform ListOfPlayers;
    public GameObject PlayerTilePrefab;
    public GameObject LobbyController;
    public static PlayerList Instance;

    public void Start()
    {
        Instance = this;
        
    }
    public void PlayerListRefresh()
    {
        
        LobbyController.GetComponent<LobbyController>().getPlayersList();
        
    }
    public void UpadatePlayerList(List<string> PlayerListID)
    {
        if (PlayerListID == null || PlayerListID.Count == 0)
        {
            Debug.Log("Lista graczy jest pusta");
            return;
        }

        foreach (Transform child in ListOfPlayers.transform)
        {
            Destroy(child.gameObject);
        }

        for (int i = 0; i + 1 < PlayerListID.Count; i += 2)
        {
            string playerId = PlayerListID[i];
            bool isHost = PlayerListID[i + 1] == "host";

            addPlayerToList(playerId, isHost);
        }
    }

    public void addPlayerToList(string PlayerId,bool Host)
    {
        var playertile = Instantiate(PlayerTilePrefab,new Vector3(0,0,0),quaternion.identity,ListOfPlayers.transform);
        playertile.gameObject.GetComponent<PlayerTileInput>().Init(PlayerId,Host);
      
        

    }
}
