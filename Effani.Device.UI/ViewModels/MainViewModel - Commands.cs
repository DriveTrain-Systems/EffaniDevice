using DevExpress.CodeParser;
using DevExpress.Mvvm;
using DevExpress.Mvvm.CodeGenerators;
using DevExpress.Mvvm.DataAnnotations;
using DevExpress.Xpf.CodeView;
using DevExpress.Xpf.Core;
using DevExpress.XtraScheduler.Commands;
using Drivetrain.Robotics.Control;
using Drivetrain.Robotics.Process;
using Effani.Device.DataCollection;
using Effani.Device.Control;
using Serilog;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using System.Windows;
using System.Windows.Input;

namespace Effani.Device.UI
{
	public partial class MainViewModel : ViewModelBase, IDisposable
	{
		#region Public methods
		[Command]
		public void AcceptSample()
		{
			var job = new Job($"{CurrentLoadingSample.Well.Label} sample loaded.");
			job.Commands.Add(new StartTimer(CurrentLoadingSample.BasalIncubationTimer, $"{CurrentLoadingSample.Well.Label} basal incubation", _device));
			_processEngine.QueuePriorityJob(job);

			_processEngine.HoldQueueForHighPriorityJob = false;

			SamplesInBasal.Add(new TestWellViewModel(CurrentLoadingSample));
			UnloadedTestsCount--;
			PrepareNextSampleForLoading();
		}
		[Command]
		public void CancelAssayToCleanUp()
		{
			if (DXMessageBox.Show("Cancel this assay and go to clean up? Samples that are not finished will be abandoned.", "Cancel Assay",
					MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
				return;

			_processEngine.ClearPendingJobs();
			if (Assay != null)
			{
				var finished = SamplesComplete.Select(s => s.TestWell).ToHashSet();
				foreach (var test in Assay.AllTestWells.Where(t => !finished.Contains(t)))
					test.Canceled = true;
				Assay.Cancel();
			}
			SamplesInBasal.Clear();
			SamplesInNadh.Clear();
			SamplesInKoh.Clear();
			SamplesInDna.Clear();
			PreparedToLoadSample = false;
			PreparingToLoadSample = false;
			CurrentLoadingSample = null;
			NumberOfSamples = SamplesComplete.Count();
			UnloadedTestsCount = 0;
			TimerStatusTitle = null;
			TimerStatusMessage = null;
			AddMessage("Assay canceled", true);
			AssayComplete = true;
			GoToCleanUpPage?.Invoke(this, new EventArgs());
		}
		[Command]
		public void StartNewAssay()
		{
			ResetForNewAssay();
			ResetWizardPage?.Invoke(this, new EventArgs());
		}
		[Command]
		public void NextPage()
		{
			AdvanceWizardPage?.Invoke(this, new EventArgs());
		}
		[Command]
		public void FluidLoaded()
		{
			FluidLoadingComplete = true;
			var job = new Job("Priming fluid pumps.");
			job.Commands.Add(new EmitFluid(Axis.DnaReagent, _config.Settings.InitialDnaFluidPrimingVolume, _device));
			job.Commands.Add(new EmitFluid(Axis.Koh, _config.Settings.InitialKohFluidPrimingVolume, _device));
			job.Commands.Add(new EmitFluid(Axis.Nadh, _config.Settings.InitialNadhFluidPrimingVolume, _device));
			job.Commands.Add(new EmitFluid(Axis.Basal, _config.Settings.InitialBasalFluidPrimingVolume, _device));
			job.Commands.Add(new NotifyComplete((command) => { NotifyFluidPrimingComplete(); }, "Notify fluid priming complete.", _device));
			_processEngine.QueueJob(job);
		}
		/// <summary>
		/// The operator has entered the current well's animal identifier and confirmed it (Enter in the field, or Continue):
		/// dispense the well's basal media and bring it to the loading position.
		/// </summary>
		[Command]
		public void PrepareSample()
		{
			if (CanPrepareSample())
				InjectSample();
		}
		public bool CanPrepareSample() =>
			StandardsComplete && CurrentLoadingSample is not null && !String.IsNullOrWhiteSpace(CurrentLoadingSample.AnimalId)
			&& !_preparingToLoadSample && !PreparedToLoadSample;
		[Command]
		public void ShowTools()
		{
			var toolsWindow = new UtilitiesView(_settingsService, _processEngine, _device, ConsoleMessages, Assay != null) { Title = "Tools" };
			toolsWindow.ShowDialog();
			RaisePropertyChanged(nameof(MaxNumberOfSamples)); // the tray and well counts may have been changed
			RaisePropertyChanged(nameof(HerdIdAndNumberOfTestsComplete));
		}
		[Command]
		public void ShowUpload()
		{
			var window = new UploadView(_assayManagerService, _settingsService) { Title = "Effani Online" };
			window.ShowDialog();
		}
		[Command]
		public void SkipRemaining()
		{
			_processEngine.HoldQueueForHighPriorityJob = false;

			if (CurrentLoadingSample is not null)
			{
				AddMessage(
					$"Skipping samples after number {CurrentLoadingSample.TestIndex}, {CurrentLoadingSample.AnimalId}, {CurrentLoadingSample.Label}", true);
				var currentIndex = Assay.AllTestWells.IndexOf(CurrentLoadingSample);
				foreach (var test in Assay.AllTestWells.Skip(currentIndex))
					test.Canceled = true;
				UnloadedTestsCount = 0;
				NumberOfSamples = currentIndex;
			}
			CurrentLoadingSample = null; // triggers the loading process is complete
			PreparedToLoadSample = false;
			UnloadedTestsCount = 0;
			if (SamplesComplete.Count() == NumberOfSamples)
			{
				AddMessage("Assay complete", true);
				AssayComplete = true;
			}
			AdvanceWizardPage?.Invoke(this, new EventArgs());
		}
		[Command]
		public void SkipSample()
		{
			_processEngine.HoldQueueForHighPriorityJob = false;

			AddMessage($"Skipping sample in {CurrentLoadingSample.Well.Label}", true);
			CurrentLoadingSample.Canceled = true;
			SamplesComplete.Add(new TestWellViewModel(CurrentLoadingSample));
			PrepareNextSampleForLoading();
		}
		[Command]
		public void TraysLoaded()
		{
            new System.Threading.Thread(() => Assay.EstablishStandards()).Start();
			AdvanceWizardPage?.Invoke(this, new EventArgs());
		}
		#endregion
	}
}
