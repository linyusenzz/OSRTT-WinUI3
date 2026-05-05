using CommunityToolkit.Mvvm.ComponentModel;
using OSRTT_WinUI3.Services;

namespace OSRTT_WinUI3.ViewModels
{
    public partial class InputLagViewModel : ObservableObject
    {
        private readonly SerialPortService _serialService;

        [ObservableProperty]
        private bool _hasData;

        [ObservableProperty]
        private double _averageInputLag;

        [ObservableProperty]
        private double _timeBetween = 0.3;

        [ObservableProperty]
        private int _numberOfClicks = 20;

        public InputLagViewModel(SerialPortService serialService)
        {
            _serialService = serialService;
        }
    }
}