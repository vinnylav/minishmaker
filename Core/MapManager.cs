using System;
using System.Collections.Generic;
using System.Linq;
using MinishMaker.Utilities;

namespace MinishMaker.Core
{
    public class MapManager
    {
        // Area wrapper for room list
        public struct Area
        {
            public int Index { get; private set; }
            private readonly List<Room> AreaRooms;
            public byte[] areaInfo;

            public Area(int index)
            {
                Index = index;
                areaInfo = new byte[4];
                AreaRooms = new List<Room>();
            }

            public void Add(Room room)
            {
                AreaRooms.Add(room);
            }

            public int Count
            {
                get { return AreaRooms.Count; }
            }


            public List<Room> Rooms
            {
                get { return AreaRooms; }
            }
        }

        public static MapManager Instance { get; private set; }

        public List<Area> MapAreas { get; private set; }

        readonly Dictionary<int, MixedTiles> mixes = new Dictionary<int, MixedTiles>();

        /// <summary>The mixed tiles of an area as they are now, saved or not, or null.</summary>
        public MixedTiles MixOf(int area)
        {
            MixedTiles mix;
            if (!mixes.TryGetValue(area, out mix))
                mixes[area] = mix = MixedTiles.PartnerOf(area) < 0 || Project.Instance == null ? null : MixedTiles.Load(Project.Instance.projectPath, area);
            return mix;
        }

        /// <summary>The mixed tiles that this room shows, or null.</summary>
        public MixedTiles MixOf(int area, int room)
        {
            var mix = MixOf(area);
            return mix != null && mix.IsFor(room) ? mix : null;
        }

        readonly Dictionary<int, SortedDictionary<int, byte[]>> pieces = new Dictionary<int, SortedDictionary<int, byte[]>>();

        /// <summary>The small pictures that were drawn for an area's own tiles, as they are now, saved or not. See OwnTiles.</summary>
        public SortedDictionary<int, byte[]> PiecesOf(int area)
        {
            SortedDictionary<int, byte[]> found;
            if (!pieces.TryGetValue(area, out found))
                pieces[area] = found = Project.Instance == null ? new SortedDictionary<int, byte[]>() : OwnTiles.LoadPieces(Project.Instance.projectPath, area);
            return found;
        }

        public void SetMix(int area, MixedTiles mix)
        {
            mixes[area] = mix;
            foreach (var room in MapAreas.Where(a => a.Index == area).SelectMany(a => a.Rooms)) room.UseMix(area, mix != null && mix.IsFor(room.Index) ? mix : null);
        }

        public MapManager()
        {
            Instance = this;

            RegenerateMapList();
        }

        public bool HasRoom(int area, int room) { return MapAreas.Any(a => a.Index == area && a.Rooms.Any(r => r.Index == room)); }

        /// <summary>Lists a room that was just made, see Project.AddRoom.</summary>
        internal Room AddRoom(int area, int index)
        {
            var rooms = MapAreas.Single(a => a.Index == area).Rooms;
            var room = new Room(index);
            rooms.Insert(rooms.Count(r => r.Index < index), room);
            return room;
        }

        internal void RemoveRoom(int area, int index) { MapAreas.Single(a => a.Index == area).Rooms.RemoveAll(r => r.Index == index); }

        public Room FindRoom(int areaIndex, int roomIndex)
        {
            int foundIndex = 0;

            for (int i = 0; i < MapAreas.Count; i++)
            {
                if (MapAreas[i].Index == areaIndex)
                {
                    foundIndex = i;
                    break;
                }
                if (i == MapAreas.Count - 1)
                {
                    throw new Exception("Could not find any area with index: " + areaIndex.Hex());
                }
            }

            var area = MapAreas[foundIndex];
            for (int j = 0; j < area.Rooms.Count; j++)
            {
                if (area.Rooms[j].Index == roomIndex)
                {
                    foundIndex = j;
                    break;
                }
                if (j == area.Rooms.Count - 1)
                {
                    throw new Exception("Could not find any room with index: " + roomIndex.Hex() + " in area: " + areaIndex.Hex());
                }
            }

            return area.Rooms[foundIndex];
        }

        private void RegenerateMapList()
        {
            List<Area> areas = new List<Area>();
            // Loop through known map address table.
            for (int areaNum = 0; areaNum < 0x90; areaNum++)
            {
                Area area = new Area(areaNum);
                for (int roomNum = 0; roomNum < 0x40; roomNum++)
                {
                    if (IsValidRoom(areaNum, roomNum))
                    {
                        if (IsStableRoom(areaNum, roomNum))
                            area.Add(new Room(roomNum));
                    }

                    else break;
                }

                // At least one room in area, so add to list.
                if (area.Count > 0)
                {
                    areas.Add(area);
                }
            }
            MapAreas = areas;
        }

        private bool IsValidRoom(int area, int room)
        {
            // Area addresses are 4 bytes long
            int searchaddr = ROM.Instance.headers.MapHeaderBase + (area << 2);
            int addr = (ROM.Instance.reader.ReadAddr(searchaddr));

            // Not a valid data address as doesn't point to anywhere
            if (addr == 0) return false;


            int roomaddr = addr + room * 0x0A;
            int roomheader = ROM.Instance.reader.ReadUInt16(roomaddr);

            return roomheader != 0xFFFF;
        }

        private bool IsStableRoom(int area, int room)
        {
            int areasearchaddr = ROM.Instance.headers.AreaMetadataBase + (area << 2);
            int areaaddr = ROM.Instance.reader.ReadAddr(areasearchaddr);

            // This used to happen sometimes for some reason, so I left the check in
            if (areaaddr == 0x000000) return false;

            int roomsearchaddr = areaaddr + (room << 2);
            int roomaddr = ROM.Instance.reader.ReadAddr(roomsearchaddr);

            // If the room is considered valid and has metadata, it's probably stable. BUG: Fortress of Winds 05 and 06, as well as Area 67 Room 04 are false positives
            return roomaddr != 0x000000;
        }
    }
}
