using TMPro;
using UnityEngine;
using UnityEngine.UI;
public class PlayerTileInput : MonoBehaviour
{
    public TMP_Text Username;
    
    
    public Sprite Host, Player;

    public void Init(string playerId,bool host)
    {
        if(host)
        {
            GetComponent<Image>().sprite = Host;
        }
        else
        {
            GetComponent<Image>().sprite = Player;
        }
        Username.text = playerId;
    }
}
