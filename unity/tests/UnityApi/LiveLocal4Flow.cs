using System;
using System.Linq;
using System.Threading.Tasks;
using Noddsay.Networking;
using Noddsay.Networking.Dtos;
using Noddsay.Networking.Services;

static class LiveLocal4Flow
{
    public static async Task Run(string url)
    {
        if(!Uri.TryCreate(url,UriKind.Absolute,out var endpoint) || endpoint.Scheme!="http" || !endpoint.IsLoopback)
            throw new InvalidOperationException("LiveLocal4Flow requires a disposable loopback backend; remote account creation is forbidden.");
        using var api=new ApiClient(url);
        var authApi=new AuthApi(api);
        string email="local4-sdk-"+Guid.NewGuid().ToString("N")+"@example.com", password="Live_local4_password_123!";
        var user=await authApi.RegisterAsync(new RegisterRequest{email=email,password=password,displayName="로컬 API 검증"});
        if(user.displayName!="로컬 API 검증") throw new Exception("Unexpected local account contract");
        var auth=new AuthSessionManager(api);await auth.LoginAsync(new LoginRequest{email=email,password=password});
        try
        {
            var game=new LocalGameClient(auth);await game.LoadAsync();
            string map=Environment.GetEnvironmentVariable("NODDSAY_LOCAL4_TEST_MAP") ?? "local4-api-test";
            game.Prepare(map,game.Characters.characters.Where(c=>c.active && c.unlocked).Take(4).Select(c=>c.characterId).ToArray());
            game.Begin(true,4); // Simulated tracking gate; does not exercise a real camera.
            game.RecordItem("LOCAL4_TEST_ITEM");game.Finish(true);await game.SavePendingAsync();
            if(game.LastReceipt==null || game.PendingCount!=0) throw new Exception("Progress was not acknowledged");
            var progress=await new CatalogApi(auth).AchievementsAsync();
            if(progress.achievements.Single(a=>a.achievementId=="LOCAL4_TEST_CLEAR").progressValue!=1) throw new Exception("Unexpected achievement progress");
            var characters=await new CatalogApi(auth).CharactersAsync();
            if(!characters.characters.Single(c=>c.characterId=="local4-test-unlock").unlocked) throw new Exception("Character unlock missing");
            await game.SavePendingAsync();
            Console.WriteLine("PASS: live local4 email/catalog/progress/unlock/logout; test user="+user.userId);
        }
        finally { await auth.LogoutAsync(); }
    }
}
