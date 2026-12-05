using System.Collections.ObjectModel;
using System.Windows.Input;
using Cintre.App.Helpers;
using Cintre.App.Models;

namespace Cintre.App.ViewModels;

// Propriétaire : Essomba (S2-08)
public class ChatViewModel : ViewModelBase
{
    public ObservableCollection<ConversationResume> Conversations { get; } = new();
    public ObservableCollection<Message> MessagesCourants { get; } = new();

    private string _texteSaisi = "";
    public string TexteSaisi { get => _texteSaisi; set => SetProperty(ref _texteSaisi, value); }

    private int _nonLus;
    public int NonLus { get => _nonLus; set => SetProperty(ref _nonLus, value); }

    public ICommand EnvoyerCommand { get; set; } = null!;
    public ICommand OuvrirConversationCommand { get; set; } = null!;
    public ICommand ExecuterActionCommand { get; set; } = null!;
}