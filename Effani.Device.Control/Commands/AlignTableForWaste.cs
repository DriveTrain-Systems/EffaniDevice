using Drivetrain.Robotics.Control;
using System;
using System.Linq;

namespace Effani.Device.Control
{
	/// <summary>
	/// Moves the table to one of the two waste locations (Waste Left or Waste Right), so that a pump can be primed without the
	/// fluid landing on the table.
	/// </summary>
	public class AlignTableForWaste(WasteSide side, EffaniDeviceControl device, TimeSpan? timeout = null)
		: MoveTableAbsolute(device, device.Configuration.Settings.GetWasteLocation(side), timeout)
	{
		/// <summary>Moves the table to the waste location set for <paramref name="pump"/>.</summary>
		public AlignTableForWaste(Axis pump, EffaniDeviceControl device, TimeSpan? timeout = null)
			: this(device.Configuration.Settings.GetWasteSide(pump), device, timeout)
		{
		}

		public override string Description => $"Align table for waste disposal ({Side.ToString().ToLowerInvariant()}).";

		public WasteSide Side { get; } = side;
	}
}
