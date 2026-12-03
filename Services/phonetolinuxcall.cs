using System;
using System.Net.Http;
using System.Threading.Tasks;

namespace phonetolinux.Services
{
    public class PhonetoLinuxCall
    {
        private readonly PhoneCallPlugin _plugin;

        public PhonetoLinuxCall()
        {
            _plugin = new PhoneCallPlugin(new HttpClient { Timeout = TimeSpan.FromSeconds(5) });
        }

        public Task<bool> StartCallAsync(string phoneNumber) => _plugin.StartCallAsync(phoneNumber);
        public Task<bool> AnswerCallAsync() => _plugin.AnswerCallAsync();
        public Task<bool> EndCallAsync() => _plugin.EndCallAsync();
    }
}
