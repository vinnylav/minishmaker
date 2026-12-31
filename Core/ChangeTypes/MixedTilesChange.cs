using MinishMaker.Utilities;

namespace MinishMaker.Core.ChangeTypes
{
    /// <summary>The tiles of two areas together (see MixedTiles). An empty file means that the area is back to its own tiles.</summary>
    public class MixedTilesChange : Change
    {
        public MixedTilesChange(int areaId) : base(areaId, 0, DataType.mixedTiles) { }

        public override string GetFolderLocation() { return "/Area " + StringUtil.AsStringHex2(areaId); }

        public override string GetEAString(out byte[] binDat)
        {
            var mix = MapManager.Instance.MixOf(areaId);
            binDat = mix == null ? new byte[0] : mix.ToFile();
            return "// Read by MinishMaker's own World builds and Play.\r\n";
        }

        public override bool Compare(Change change) { return change.changeType == changeType && change.areaId == areaId; }
    }
}
