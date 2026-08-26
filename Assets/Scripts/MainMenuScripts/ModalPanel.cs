using UnityEngine;
using TMPro;

public class ModalPanel : MonoBehaviour
{
    public TMP_Text messageText;
    public void Start()
    {
        closeModalPanel();
    }

    public void showModalPanel(string message)
    {
        Debug.Log(message);
        messageText.text = message;
        this.gameObject.GetComponent<Transform>().SetAsLastSibling();
    }

    public void closeModalPanel()
    {
        Debug.Log("offmodal");
        this.gameObject.GetComponent<Transform>().SetAsFirstSibling();
        
    }
}
