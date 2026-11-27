using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace Kurisu.TemplateTransfer
{
	/// <summary>
	/// Dry-run preview for the import: one row per planned item, ticked items are applied when the
	/// user confirms. Nothing is changed in the project until Apply is clicked.
	/// </summary>
	public partial class ImportPreviewWindow : Window
	{
		public bool Confirmed { get; private set; }

		private List<PlanItem> mItems;

		public ImportPreviewWindow()
		{
			InitializeComponent();

			// Articy's modal ShowDialog sometimes opens without focus; activate on Loaded so the
			// first click registers (same workaround as the VoiceOverTools windows).
			Loaded += (_, _) =>
			{
				Activate();
				MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
			};
		}

		public void Populate(string aSummary, List<PlanItem> aItems)
		{
			mItems = aItems;
			SummaryTextBlock.Text = aSummary;
			ItemsListBox.ItemsSource = aItems;
			ApplyButton.IsEnabled = aItems.Any(i => i.Selectable);
		}

		private void ApplyButton_Click(object aSender, RoutedEventArgs aArgs)
		{
			var count = mItems.Count(i => i.Selectable && i.Selected);
			if (count == 0)
			{
				MessageBox.Show(this, "No items are ticked.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
				return;
			}

			var answer = MessageBox.Show(this,
				$"Apply {count} ticked item(s) to this project?\n\nMake sure you are working on a copy or have a backup: whether articy can undo these changes has not been tested.",
				Title, MessageBoxButton.OKCancel, MessageBoxImage.Question);
			if (answer != MessageBoxResult.OK)
				return;

			Confirmed = true;
			Close();
		}

		private void CancelButton_Click(object aSender, RoutedEventArgs aArgs)
		{
			Confirmed = false;
			Close();
		}
	}
}
