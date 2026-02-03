using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using MessengerServer.Repositories;
using MessengerServer.Models;
using MessengerServer.TcpServer;

// 설정 파일 로드
var configuration = new ConfigurationBuilder()
    .SetBasePath(Directory.GetCurrentDirectory())
    .AddJsonFile("appsettings.json", optional: false)
    .Build();

// 서비스 컨테이너 설정
var services = new ServiceCollection();

// SQL Server 연결 설정
services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(configuration.GetConnectionString("DefaultConnection")));

// Repository 등록
services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
services.AddScoped<IUserRepository, UserRepository>();
services.AddScoped<IChatRoomRepository, ChatRoomRepository>();
services.AddScoped<IMessageRepository, MessageRepository>();

var serviceProvider = services.BuildServiceProvider();

// 데이터베이스 연결 확인
using (var scope = serviceProvider.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    try
    {
        var canConnect = context.Database.CanConnect();
        if (canConnect)
        {
            Console.WriteLine("[OK] 데이터베이스 연결 성공: SoleTopMessengerDB");
        }
        else
        {
            Console.WriteLine("[ERROR] 데이터베이스 연결 실패");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR] 데이터베이스 연결 오류: {ex.Message}");
    }
}

// TCP 서버 시작 (Pure Binary Protocol)
var tcpServer = new TcpMessengerServerBinary(serviceProvider);

// Ctrl+C 처리
Console.CancelKeyPress += (sender, e) =>
{
    e.Cancel = true;
    Console.WriteLine("\n서버 종료 중...");
    tcpServer.Stop();
    Environment.Exit(0);
};

// 서버 시작 (0.0.0.0 = 모든 네트워크 인터페이스)
await tcpServer.StartAsync("0.0.0.0", 8080);
