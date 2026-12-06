using Microsoft.Data.Sqlite;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using Battleship.Shared;

namespace Battleship.Client.Services;

// Lấy bảng xếp hạng từ SQLite (battleship.db) hoặc REST API của Supabase.
// - BATTLESHIP_DB=sqlite   -> đọc trực tiếp từ file SQLite battleship.db
// - BATTLESHIP_DB=supabase -> gọi REST API của Supabase
// - Không đặt BATTLESHIP_DB -> tự ưu tiên SQLite nếu tìm thấy battleship.db (đồng bộ với Server), ngược lại dùng Supabase.
public class LeaderboardService
{
    // Địa chỉ project và publishable key của Supabase.
    // Publishable key sinh ra để công khai trong ứng dụng client, dữ liệu được bảo vệ bằng RLS bên Supabase
    // (bảng gốc bị khóa, chỉ view "leaderboard" đọc được). KHÔNG BAO GIỜ để secret key / mật khẩu DB ở đây.
    // Muốn đổi sang project khác thì đặt biến môi trường SUPABASE_URL và SUPABASE_PUBLISHABLE_KEY.
    private const string DefaultUrl = "https://hqhggiixuqhhpuydparb.supabase.co";
    private const string DefaultKey = "sb_publishable__CEmQx8woYvxjvD0qUCeKg_4Gf8LMA3";

    private static readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

    private readonly string _baseUrl;
    private readonly string _key;

    public LeaderboardService()
    {
        _baseUrl = (Environment.GetEnvironmentVariable("SUPABASE_URL") ?? DefaultUrl).TrimEnd('/');
        _key = Environment.GetEnvironmentVariable("SUPABASE_PUBLISHABLE_KEY") ?? DefaultKey;
    }

    // Lấy top N người chơi, điểm cao nhất lên đầu (bằng điểm thì ai nhiều trận thắng hơn đứng trước)
    public async Task<List<LeaderboardEntryDto>> GetTopAsync(int top = 10)
    {
        if (NetworkManager.Instance != null)
        {
            try
            {
                if (!NetworkManager.Instance.IsConnected)
                {
                    await NetworkManager.Instance.ConnectAsync("127.0.0.1", 8000);
                }

                if (NetworkManager.Instance.IsConnected)
                {
                    return await GetTopFromServerAsync(top);
                }
            }
            catch
            {
                // Nếu server chưa hỗ trợ hoặc timeout thì fallback sang SQLite cục bộ / Supabase
            }
        }

        string? dbMode = Environment.GetEnvironmentVariable("BATTLESHIP_DB")?.Trim();

        if (string.Equals(dbMode, "sqlite", StringComparison.OrdinalIgnoreCase))
        {
            return await GetTopFromSqliteAsync(top);
        }

        if (string.Equals(dbMode, "supabase", StringComparison.OrdinalIgnoreCase))
        {
            return await GetTopFromSupabaseAsync(top);
        }

        string? sqlitePath = ResolveSqliteDbPath();
        if (!string.IsNullOrEmpty(sqlitePath))
        {
            return await GetTopFromSqliteAsync(top, sqlitePath);
        }

        return await GetTopFromSupabaseAsync(top);
    }

    private static async Task<List<LeaderboardEntryDto>> GetTopFromServerAsync(int top)
    {
        var tcs = new TaskCompletionSource<List<LeaderboardEntryDto>>(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnPacket(Packet packet)
        {
            if (packet.Type == PacketType.GetLeaderboardResponse)
            {
                try
                {
                    var res = packet.DeserializePayload<LeaderboardResponseDto>();
                    if (res != null && res.Success)
                    {
                        tcs.TrySetResult(res.Entries ?? new List<LeaderboardEntryDto>());
                    }
                    else
                    {
                        tcs.TrySetException(new InvalidOperationException(res?.Message ?? "Server trả về lỗi bảng xếp hạng."));
                    }
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            }
            else if (packet.Type == PacketType.Error)
            {
                var err = packet.DeserializePayload<ErrorDto>();
                if (err != null && err.Message.Contains("GetLeaderboardRequest", StringComparison.OrdinalIgnoreCase))
                {
                    tcs.TrySetException(new NotSupportedException(err.Message));
                }
            }
        }

        NetworkManager.Instance.OnPacketReceived += OnPacket;
        try
        {
            await NetworkManager.Instance.SendAsync(Packet.Create(PacketType.GetLeaderboardRequest, top));
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var reg = cts.Token.Register(() => tcs.TrySetException(new TimeoutException("Hết thời gian chờ bảng xếp hạng từ server.")));
            return await tcs.Task;
        }
        finally
        {
            NetworkManager.Instance.OnPacketReceived -= OnPacket;
        }
    }

    private async Task<List<LeaderboardEntryDto>> GetTopFromSupabaseAsync(int top)
    {
        string url = _baseUrl + "/rest/v1/leaderboard?select=*&order=Score.desc,Wins.desc&limit=" + top;

        using (var req = new HttpRequestMessage(HttpMethod.Get, url))
        {
            req.Headers.Add("apikey", _key);   // chỉ cần header này là đủ

            using (var res = await _http.SendAsync(req))
            {
                string json = await res.Content.ReadAsStringAsync();

                if (!res.IsSuccessStatusCode)
                {
                    throw new HttpRequestException("Supabase trả về lỗi " + (int)res.StatusCode + ": " + json);
                }

                return JsonSerializer.Deserialize<List<LeaderboardEntryDto>>(json, JsonConfig.Options)
                       ?? new List<LeaderboardEntryDto>();
            }
        }
    }

    private static async Task<List<LeaderboardEntryDto>> GetTopFromSqliteAsync(int top, string? resolvedPath = null)
    {
        string? dbPath = resolvedPath ?? ResolveSqliteDbPath();
        System.Diagnostics.Debug.WriteLine($"[Leaderboard] Dang doc SQLite tai: {dbPath ?? "(NULL)"}");

        if (string.IsNullOrEmpty(dbPath) || !File.Exists(dbPath))
        {
            throw new FileNotFoundException("Không tìm thấy file SQLite battleship.db.");
        }

        var result = new List<LeaderboardEntryDto>();
        var connStr = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWrite, // Tránh lỗi SQLite Error 14 (WAL) khi Server đang mở DB
            DefaultTimeout = 5
        }.ToString();

        await using var conn = new SqliteConnection(connStr);
        await conn.OpenAsync();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
        SELECT Username, Wins, Losses, Score
        FROM Users
        ORDER BY Score DESC, Wins DESC, Username ASC
        LIMIT @top;";
        cmd.Parameters.AddWithValue("@top", top);

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            result.Add(new LeaderboardEntryDto
            {
                Username = reader.IsDBNull(0) ? string.Empty : reader.GetString(0),
                Wins = reader.IsDBNull(1) ? 0 : reader.GetInt32(1),
                Losses = reader.IsDBNull(2) ? 0 : reader.GetInt32(2),
                Score = reader.IsDBNull(3) ? 0 : reader.GetInt32(3)
            });
        }

        return result;
    }

    private static string? ResolveSqliteDbPath()
    {
        string? envPath = Environment.GetEnvironmentVariable("BATTLESHIP_SQLITE_PATH");
        if (!string.IsNullOrWhiteSpace(envPath) && File.Exists(envPath))
        {
            return envPath;
        }

        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] startDirs =
        {
        Directory.GetCurrentDirectory(),
        AppContext.BaseDirectory
    };

        foreach (string startDir in startDirs)
        {
            if (string.IsNullOrWhiteSpace(startDir)) continue;

            var dir = new DirectoryInfo(startDir);
            for (int i = 0; i < 10 && dir != null; i++)
            {
                string directPath = Path.Combine(dir.FullName, "battleship.db");
                if (File.Exists(directPath))
                {
                    candidates.Add(directPath);
                }

                // Nếu leo tới thư mục gốc repo (có .git hoặc .sln) thì dừng sau khi kiểm tra xong
                if (Directory.Exists(Path.Combine(dir.FullName, ".git")) ||
                    dir.GetFiles("*.sln").Length > 0)
                {
                    break;
                }

                dir = dir.Parent;
            }
        }

        // Chọn file có dữ liệu và được Server ghi gần nhất
        return candidates
            .Select(p => new FileInfo(p))
            .Where(f => f.Exists && f.Length > 0)
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .FirstOrDefault()?.FullName;
    }
}
