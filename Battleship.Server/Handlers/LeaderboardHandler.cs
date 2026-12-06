using Battleship.Server.Models;
using Battleship.Shared;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Battleship.Server.Handlers
{
    public class LeaderboardHandler : IPacketHandler
    {
        public async Task HandleAsync(ClientSession session, Packet packet)
        {
            int top = 10;
            try
            {
                int requestedTop = packet.DeserializePayload<int>();
                if (requestedTop > 0)
                {
                    top = Math.Min(requestedTop, 50);
                }
            }
            catch
            {
                top = 10;
            }

            try
            {
                using var db = new AppDbContext();
                var entries = await db.Users
                    .AsNoTracking()
                    .OrderByDescending(u => u.Score)
                    .ThenByDescending(u => u.Wins)
                    .ThenBy(u => u.Username)
                    .Take(top)
                    .Select(u => new LeaderboardEntryDto
                    {
                        Username = u.Username,
                        Wins = u.Wins,
                        Losses = u.Losses,
                        Score = u.Score
                    })
                    .ToListAsync();

                var response = new LeaderboardResponseDto
                {
                    Success = true,
                    Entries = entries
                };

                await session.SendAsync(Packet.Create(PacketType.GetLeaderboardResponse, response));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[LeaderboardHandler] Lỗi truy vấn DB: {ex.Message}");
                await session.SendAsync(Packet.Create(PacketType.GetLeaderboardResponse, new LeaderboardResponseDto
                {
                    Success = false,
                    Message = ex.Message
                }));
            }
        }
    }
}
