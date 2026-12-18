using Drivetrain.Robotics.Control;
using Drivetrain.Robotics.Process;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Effani.Device.Control
{
	public static class PrimingCommands
	{
		/// <summary>
		/// The commands that prime fluid pumps, in the order given: before each pump the table is moved to that pump's waste
		/// location (Waste Left or Waste Right), so the fluid does not land on it. The table is not moved again for a pump that
		/// uses the same waste location as the pump before it.
		/// </summary>
		public static List<Command> Prime(EffaniDeviceControl device, params (Axis Pump, int MicroLiters)[] pumps)
		{
			var commands = new List<Command>();
			WasteSide? side = null;
			foreach (var (pump, microLiters) in pumps)
			{
				var pumpSide = device.Configuration.Settings.GetWasteSide(pump);
				if (pumpSide != side)
				{
					commands.Add(new AlignTableForWaste(pumpSide, device));
					side = pumpSide;
				}
				commands.Add(new EmitFluid(pump, microLiters, device));
			}
			return commands;
		}
	}
}
