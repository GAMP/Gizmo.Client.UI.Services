using Gizmo.Server.Exceptions;
using Gizmo.Web.Api.Clients;
using Gizmo.Web.Api.Models;
using Gizmo.Web.Api.User.Clients;

namespace Gizmo.Client.UI.Services
{
    internal sealed class UserUsernameService : IUserUsernameService
    {
        private readonly ProfileWebApiClient _client;

        public UserUsernameService(ProfileWebApiClient client)
        {
            _client = client;
        }

        public async Task<UserUsernameChangeResult> ChangeAsync(string newUsername, CancellationToken cancellationToken = default)
        {
            try
            {
                await _client.ChangeUsernameAsync(new UserRenameModel() { NewUsername = newUsername }, cancellationToken);
                return UserUsernameChangeResult.Success;
            }
            catch (Exception ex) when (ex.IsExceptionCode(ExceptionCode.NonUniqueEntityValue))
            {
                return UserUsernameChangeResult.UsernameInUse;
            }
        }
    }
}
