using System;
using MinishMaker.Utilities;

namespace MinishMaker.Core.ChangeTypes
{
    /// <summary>One layer of another phase of a room, see WorldLayout.Phases.</summary>
    public class PhaseDataChange : Change
    {
        public PhaseDataChange(int areaId, int roomId, DataType type) : base(areaId, roomId, type) { }

        /// <summary>The kind of data that a layer of a phase is saved as. Phase 1 is the room's own drawing.</summary>
        public static DataType TypeOf(int phase, int layer)
        {
            if (phase == 1) return layer == 1 ? DataType.bg1Data : DataType.bg2Data;
            return (DataType)((int)DataType.phase2bg1Data + (phase - 2) * 2 + layer - 1);
        }

        /// <summary>Which phase and layer this is. False for anything else, the room's own drawing included.</summary>
        public static bool IsPhase(DataType type, out int phase, out int layer)
        {
            int n = type - DataType.phase2bg1Data;
            phase = n / 2 + 2;
            layer = n % 2 + 1;
            return type >= DataType.phase2bg1Data && type <= DataType.phase8bg2Data;
        }

        /// <summary>The change to make after drawing on a layer.</summary>
        public static Change Of(int area, int room, int phase, int layer)
        {
            if (phase > 1) return new PhaseDataChange(area, room, TypeOf(phase, layer));
            return layer == 1 ? (Change)new Bg1DataChange(area, room) : new Bg2DataChange(area, room);
        }

        public override string GetFolderLocation() { return "/Area " + StringUtil.AsStringHex2(areaId) + "/Room " + StringUtil.AsStringHex2(roomId); }

        public override string GetEAString(out byte[] binDat)
        {
            binDat = null;
            MapManager.Instance.FindRoom(areaId, roomId).GetSaveData(ref binDat, changeType);
            return "// Read by MinishMaker's own World builds and Play.\r\n";
        }

        public override bool Compare(Change change) { return change.changeType == changeType && change.areaId == areaId && change.roomId == roomId; }
    }
}
