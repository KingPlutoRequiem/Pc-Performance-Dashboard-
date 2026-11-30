using System.IO.MemoryMappedFiles;
using System.Text;
using PcPerfDashboard.Core.Interfaces;

namespace PcPerfDashboard.Core.Services.Fps;

/// <summary>
/// Reads live game FPS and frame-time from RivaTuner Statistics Server (RTSS) shared memory
/// ("RTSSSharedMemoryV2") when RTSS is running. Requires zero elevation and zero DLL injection.
/// </summary>
public sealed class RtssFpsProvider : IFpsProvider
{
    private const string MapName = "RTSSSharedMemoryV2";
    private const uint RtssSignature = 0x52545353; // 'RTSS'

    public string Name => "RTSS Shared Memory";

    public bool TryRead(out string? targetProcess, out double fps, out double frameTimeMs, out string statusMessage)
    {
        targetProcess = null;
        fps = 0;
        frameTimeMs = 0;

        try
        {
            using var mmf = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read);
            using var accessor = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);

            uint signature = accessor.ReadUInt32(0);
            if (signature != RtssSignature)
            {
                statusMessage = "RTSS shared memory signature mismatch";
                return false;
            }

            uint version = accessor.ReadUInt32(4);
            uint appEntrySize = accessor.ReadUInt32(8);
            uint appArrOffset = accessor.ReadUInt32(12);
            uint appArrSize = accessor.ReadUInt32(16);

            if (version < 0x00020000 || appEntrySize == 0 || appArrSize == 0)
            {
                statusMessage = "RTSS running, no active 3D application detected";
                return false;
            }

            uint bestFrames = 0;
            uint bestTimeUs = 0;
            string? bestName = null;

            uint count = Math.Min(appArrSize, 256);
            for (uint i = 0; i < count; i++)
            {
                long offset = appArrOffset + (i * appEntrySize);
                if (offset + 280 > accessor.Capacity) break;

                uint pid = accessor.ReadUInt32(offset);
                if (pid == 0) continue;

                // dwTime0 at +264, dwTime1 at +268, dwFrames at +272, dwFrameTime at +276 (in us)
                uint time0 = accessor.ReadUInt32(offset + 264);
                uint time1 = accessor.ReadUInt32(offset + 268);
                uint frames = accessor.ReadUInt32(offset + 272);
                uint frameTimeUs = accessor.ReadUInt32(offset + 276);

                if (frames > 0 && time1 > time0)
                {
                    if (frames >= bestFrames)
                    {
                        bestFrames = frames;
                        bestTimeUs = frameTimeUs;
                        byte[] nameBytes = new byte[260];
                        accessor.ReadArray(offset + 4, nameBytes, 0, 260);
                        int nul = Array.IndexOf(nameBytes, (byte)0);
                        string fullPath = Encoding.ASCII.GetString(nameBytes, 0, nul >= 0 ? nul : 260);
                        bestName = Path.GetFileNameWithoutExtension(fullPath);
                        fps = frames * 1000.0 / (time1 - time0);
                        frameTimeMs = frameTimeUs > 0 ? frameTimeUs / 1000.0 : (fps > 0 ? 1000.0 / fps : 0);
                    }
                }
            }

            if (bestName is not null && fps > 0)
            {
                targetProcess = bestName;
                statusMessage = $"Live via RTSS ({bestName})";
                return true;
            }

            statusMessage = "RTSS active, waiting for 3D game frame";
            return false;
        }
        catch (FileNotFoundException)
        {
            statusMessage = "Inactive — Start RivaTuner (RTSS) to capture live game FPS";
            return false;
        }
        catch (Exception ex)
        {
            statusMessage = $"RTSS unavailable: {ex.Message}";
            return false;
        }
    }

    public void Dispose() { }
}
