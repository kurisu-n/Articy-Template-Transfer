using System;
using System.Windows.Media;

namespace Kurisu.TemplateTransfer
{
	/// <summary>What the import would do with one item of the file.</summary>
	public enum PlanStatus
	{
		Create,
		AddTo,
		Matches,
		Conflict,
		Note,
	}

	/// <summary>
	/// One row of the import preview. Apply is run only if the row is selectable and ticked; it
	/// returns lines for the import log.
	/// </summary>
	public class PlanItem
	{
		public PlanStatus Status { get; set; }
		public string Title { get; set; }
		public string Detail { get; set; }
		public bool Selected { get; set; }
		public bool Selectable { get; set; }

		/// <summary>Apply order: languages, variables, features, then templates, so references resolve.</summary>
		public int Order { get; set; }

		public Func<string> Apply { get; set; }

		public string StatusText
		{
			get
			{
				switch (Status)
				{
					case PlanStatus.Create: return "Create";
					case PlanStatus.AddTo: return "Add to";
					case PlanStatus.Matches: return "Already matches";
					case PlanStatus.Conflict: return "Conflict";
					default: return "Note";
				}
			}
		}

		public Brush StatusBrush
		{
			get
			{
				switch (Status)
				{
					case PlanStatus.Create: return new SolidColorBrush(Color.FromRgb(0x6C, 0xC0, 0x6C));
					case PlanStatus.AddTo: return new SolidColorBrush(Color.FromRgb(0x5C, 0xA8, 0xE0));
					case PlanStatus.Conflict: return new SolidColorBrush(Color.FromRgb(0xE0, 0x6C, 0x5C));
					case PlanStatus.Note: return new SolidColorBrush(Color.FromRgb(0xE0, 0xB0, 0x4C));
					default: return new SolidColorBrush(Color.FromRgb(0x90, 0x90, 0x90));
				}
			}
		}
	}

	/// <summary>
	/// Grid layouter that keeps the positions the import set on every property. EndFeature's default
	/// layouter re-flows properties and rejects positions set by hand.
	/// </summary>
	public class KeepPositionsLayout : Articy.Api.ObjectCustomization.IObjectCustomizationGridLayout
	{
		public bool AllowPartiallySetPositions => true;

		public void CalculateGridLayout(Articy.Api.ObjectCustomization.FeatureDescriptorBlueprint aTargetFeature)
		{
		}
	}
}
