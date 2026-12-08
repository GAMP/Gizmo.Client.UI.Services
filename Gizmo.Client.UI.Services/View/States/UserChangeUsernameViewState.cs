using Gizmo.UI;
using Gizmo.UI.View.States;
using Microsoft.Extensions.DependencyInjection;
using System.ComponentModel.DataAnnotations;

namespace Gizmo.Client.UI.View.States
{
    [Register]
    public sealed class UserChangeUsernameViewState : ValidatingViewStateBase
    {
        /// <summary>
        /// Gets new username.
        /// </summary>
        [ValidatingProperty(IsAsync = true)]
        [Required(ErrorMessageResourceType = typeof(Resources.Properties.Resources), ErrorMessageResourceName = "GIZ_GEN_VE_REQUIRED_FIELD")]
        [FileInvalidCharactersValidation]
        [StringLength(30, ErrorMessageResourceType = typeof(Resources.Properties.Resources), ErrorMessageResourceName = "GIZ_GEN_VE_MAX_LENGTH")]
        [MinLength(3, ErrorMessageResourceType = typeof(Resources.Properties.Resources), ErrorMessageResourceName = "GIZ_GEN_VE_USERNAME_MIN_LENGTH")]
        public string Username { get; internal set; } = string.Empty;

        /// <summary>
        /// Gets whether the username was changed.
        /// </summary>
        public bool IsComplete { get; internal set; }

        public bool IsLoading { get; internal set; }

        /// <summary>
        /// Gets the error of the last change request, empty when there is none.
        /// </summary>
        public string ErrorMessage { get; internal set; } = string.Empty;
    }
}
