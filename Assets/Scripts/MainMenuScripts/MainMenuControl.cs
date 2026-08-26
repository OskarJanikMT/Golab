using UnityEngine;

public class MainMenuControl : MonoBehaviour
{
   public GameObject mainMenuPanel,startPanel,multiplayerPanel,settingsPanel,LobbyPanel;
    void disableAllPanels()
   {
      GameObject[] panels = {mainMenuPanel,startPanel,multiplayerPanel,settingsPanel};
      
      foreach(GameObject p in panels)
      {
         p.SetActive(false);
      }
   }
   public void Play()
   {
      disableAllPanels();
      startPanel.SetActive(true);
   }
   public void Settings()
   {
      disableAllPanels();
      settingsPanel.SetActive(true);
   }
   public void Exit()
   {
       Application.Quit();
   }
   public void SinglePlayer()
   {
      //gra z ai
   }
   public void Multiplayer()
   {
      disableAllPanels();
      multiplayerPanel.SetActive(true);
      LobbyTiles.Instance.gameObject.GetComponent<LobbyTiles>().RefreshButton();
   }
   public void Join()
   {
      //dołączanie do lobby private
   }
   public void BackToMainMenu()
   {
      disableAllPanels();
      mainMenuPanel.SetActive(true);
   }
   public void Save()
   {
      //save ustawien zrobic

      disableAllPanels();
      mainMenuPanel.SetActive(true);
   }

  
}
