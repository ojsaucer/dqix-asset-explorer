namespace DqixAvalonia.Views;

/// <summary>Common close-tab lifecycle contract implemented by Windows and portable preview hosts.</summary>
public interface IPreviewCloseLifecycle
{
    void ResetForClose();
}
