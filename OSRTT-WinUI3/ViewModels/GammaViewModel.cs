using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OSRTT_WinUI3.Models;
using OSRTT_WinUI3.Services;

namespace OSRTT_WinUI3.ViewModels
{
    public partial class GammaViewModel : ObservableObject
    {
        [ObservableProperty]
        private ObservableCollection<int> _rgbValues = new();

        [ObservableProperty]
        private ObservableCollection<int> _lightLevels = new();

        [ObservableProperty]
        private bool _isCalibrating;

        [ObservableProperty]
        private string _statusText = "Ready";

        [ObservableProperty]
        private List<GammaResult>? _gammaTable;

        public GammaViewModel() { }

        public void UpdateFromGammaTable(List<GammaResult> table)
        {
            GammaTable = table;
            RgbValues.Clear();
            LightLevels.Clear();
            foreach (var g in table)
            {
                RgbValues.Add(g.RGB);
                LightLevels.Add(g.LightLevel);
            }
        }
    }
}
