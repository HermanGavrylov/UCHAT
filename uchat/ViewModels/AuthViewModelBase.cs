using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using uchat.Services;

namespace uchat.ViewModels;

public abstract partial class AuthViewModelBase : ViewModelBase
{
    [ObservableProperty] private string _username = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    protected async Task<AuthenticationResult?> RunAsync(
        Func<Task<AuthenticationResult>> operation)
    {
        if (IsBusy)
            return null;

        ErrorMessage = string.Empty;
        IsBusy = true;

        try
        {
            var result = await operation();

            if (!result.Success)
                ErrorMessage = AuthenticationErrorText.For(result.Error);

            return result;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            ErrorMessage = AuthenticationErrorText.For(AuthenticationError.Unknown);
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }
}