using System;
using System.Collections.Generic;

namespace BulkDelete
{
    public static class SoloFilterPolicy
    {
        public static FilterPresetValues CalculateSolo(string soloKey)
        {
            var p = new FilterPresetValues();
            if (string.IsNullOrEmpty(soloKey))
            {
                return p;
            }

            switch (soloKey.ToLowerInvariant())
            {
                case "residential": p.Residential = true; break;
                case "commercial": p.Commercial = true; break;
                case "industrial": p.Industrial = true; break;
                case "office": p.Office = true; break;
                case "buildings": p.Buildings = true; break;
                case "trees": p.Trees = true; break;
                case "props": p.Props = true; break;
                case "decals": p.Decals = true; break;
                case "moving": p.Moving = true; break;
                case "networks": p.Networks = true; break;
                case "areas": p.Areas = true; break;
                case "netroads": p.Networks = true; p.NetRoads = true; break;
                case "nettracks": p.Networks = true; p.NetTracks = true; break;
                case "netpipelines": p.Networks = true; p.NetPipelines = true; break;
                case "netpowerlines": p.Networks = true; p.NetPowerLines = true; break;
                case "netother": p.Networks = true; p.NetOther = true; break;
            }
            return p;
        }
    }
}
