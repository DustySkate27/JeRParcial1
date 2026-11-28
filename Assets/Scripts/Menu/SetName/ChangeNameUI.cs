using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ChangeNameUI : MonoBehaviour
{
    [SerializeField] private TMP_InputField nameInput;
    [SerializeField] private Button confirmButton;
    [SerializeField] private TextMeshProUGUI feedbackText; // opcional

    private void Start()
    {
        nameInput.characterLimit = PlayerDataManager.MaxNameLength;

        // Muestra el nombre actual en el input
        nameInput.text = PlayerDataManager.Instance.PlayerName;

        confirmButton.onClick.AddListener(OnConfirmClicked);
    }

    private void OnDestroy()
    {
        if (confirmButton != null)
            confirmButton.onClick.RemoveListener(OnConfirmClicked);
    }

    private void OnConfirmClicked()
    {
        // TrySetName valida, guarda en el JSON y actualiza el NickName de Photon
        bool success = PlayerDataManager.Instance.TrySetName(nameInput.text);

        if (success)
        {
            nameInput.text = PlayerDataManager.Instance.PlayerName; // muestra el nombre ya limpio
            ShowFeedback("Nombre actualizado");
        }
        else
        {
            nameInput.text = PlayerDataManager.Instance.PlayerName; // vuelve al nombre anterior
            ShowFeedback("Ingresá al menos una letra o un número");
        }
    }

    private void ShowFeedback(string message)
    {
        if (feedbackText != null)
            feedbackText.text = message;
    }
}
