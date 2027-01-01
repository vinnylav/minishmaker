using MinishMaker.Utilities;

namespace MinishMaker.Core.ChangeTypes
{
    /// <summary>The small pictures that were drawn for an area's own tiles (see OwnTiles).</summary>
    public class OwnPiecesChange : Change
    {
        public OwnPiecesChange(int areaId) : base(areaId, 0, DataType.ownPieces) { }

        public override string GetFolderLocation() { return "/Area " + StringUtil.AsStringHex2(areaId); }

        public override string GetEAString(out byte[] binDat)
        {
            binDat = OwnTiles.PiecesFile(MapManager.Instance.PiecesOf(areaId));
            return "// Read by MinishMaker's own World builds and Play.\r\n";
        }

        public override bool Compare(Change change) { return change.changeType == changeType && change.areaId == areaId; }
    }
}
