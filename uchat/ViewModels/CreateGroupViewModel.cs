using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using uchat.Models;
using uchat.Services;

namespace uchat.ViewModels;

public partial class CreateGroupViewModel : ViewModelBase
{
    private const int MaxTitleLength = 64;

    private readonly IChatService _chatService;
    private readonly ConversationSummary? _existingGroup;
    private readonly Action<ConversationSummary> _onDone;
    private readonly Action _onCancel;
    private readonly HashSet<long> _existingMemberIds = new();

    [ObservableProperty] private string _groupTitle = string.Empty;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private UserSummary? _selectedSearchResult;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private bool _isBusy;

    public CreateGroupViewModel(
        IChatService chatService,
        ConversationSummary? existingGroup,
        Action<ConversationSummary> onDone,
        Action onCancel)
    {
        _chatService = chatService;
        _existingGroup = existingGroup;
        _onDone = onDone;
        _onCancel = onCancel;

        SelectedMembers.CollectionChanged += (_, _) => ConfirmCommand.NotifyCanExecuteChanged();

        if (existingGroup is not null)
            _ = LoadExistingMembersAsync(existingGroup.ConversationId);
    }

    public bool IsCreateMode => _existingGroup is null;
    public string Heading => IsCreateMode ? "New group" : $"Add people to {_existingGroup!.Title}";
    public string ConfirmText => IsCreateMode ? "Create group" : "Add to group";

    public ObservableCollection<UserSummary> SearchResults { get; } = new();
    public ObservableCollection<UserSummary> SelectedMembers { get; } = new();

    private async Task LoadExistingMembersAsync(long conversationId)
    {
        try
        {
            GroupMembers members = await _chatService.ListMembersAsync(conversationId);
            foreach (UserSummary member in members.Members)
                _existingMemberIds.Add(member.UserId);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    [RelayCommand]
    private async Task Search()
    {
        SearchResults.Clear();
        string query = SearchText.Trim();
        if (query.Length == 0)
            return;

        try
        {
            IReadOnlyList<UserSummary> users = await _chatService.SearchUsersAsync(query);
            foreach (UserSummary user in users)
            {
                if (!_existingMemberIds.Contains(user.UserId))
                    SearchResults.Add(user);
            }

            StatusMessage = SearchResults.Count == 0 ? "No users found." : string.Empty;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusMessage = "Search failed.";
        }
    }

    partial void OnSelectedSearchResultChanged(UserSummary? value)
    {
        if (value is null)
            return;

        if (SelectedMembers.All(m => m.UserId != value.UserId))
            SelectedMembers.Add(value);

        Dispatcher.UIThread.Post(() =>
        {
            SelectedSearchResult = null;
            SearchResults.Clear();
            SearchText = string.Empty;
            StatusMessage = string.Empty;
        });
    }

    [RelayCommand]
    private void RemoveMember(UserSummary member) => SelectedMembers.Remove(member);

    private bool CanConfirm() => !IsBusy && SelectedMembers.Count > 0;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task Confirm()
    {
        string title = GroupTitle.Trim();
        if (IsCreateMode && (title.Length == 0 || title.Length > MaxTitleLength))
        {
            StatusMessage = $"Give the group a name (1 to {MaxTitleLength} characters).";
            return;
        }

        List<long> userIds = SelectedMembers.Select(m => m.UserId).ToList();

        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            if (_existingGroup is null)
            {
                ConversationSummary group = await _chatService.CreateGroupAsync(title, userIds);
                _onDone(group);
            }
            else
            {
                await _chatService.AddGroupMembersAsync(_existingGroup.ConversationId, userIds);
                _onDone(_existingGroup);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusMessage = IsCreateMode ? "Couldn't create the group." : "Couldn't add those people.";
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Cancel() => _onCancel();
}