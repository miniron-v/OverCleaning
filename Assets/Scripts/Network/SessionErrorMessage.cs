using System;
using Unity.Services.Core;
using Unity.Services.Multiplayer;

namespace OverCleaning.Network
{
    /// <summary>
    /// 팀 생성·참가 실패를 화면에 보여줄 문장으로 바꾼다.
    /// 플레이어가 고칠 수 없는 오류에는 원인을 찾을 수 있도록 오류 번호를 붙인다.
    /// </summary>
    internal static class SessionErrorMessage
    {
        public static string Get(Exception exception)
        {
            // 로그인, 로비(16xxx), 릴레이(15xxx) 오류는 모두 번호를 가진 같은 종류의 예외다.
            // 릴레이 오류는 세션 예외 안에 들어 있다.
            RequestFailedException request =
                exception as RequestFailedException ?? exception.InnerException as RequestFailedException;
            if (request != null)
                return GetRequestMessage(request.ErrorCode);

            if (exception is SessionException session)
                return GetSessionMessage(session.Error);

            return $"알 수 없는 오류가 났습니다. ({exception.GetType().Name})";
        }

        private static string GetRequestMessage(int code)
        {
            switch (code)
            {
                case 16001:
                    return "없는 팀 코드입니다. 다시 확인해 주세요.";
                case 16000:
                case 16010:
                case 16400:
                    return $"팀 코드의 형식이 맞지 않습니다. ({code})";
                case 16004:
                    return "팀이 가득 찼습니다.";
                case 16005:
                    return "더 이상 팀원을 받지 않는 팀입니다.";
                case 15008:
                case 15009:
                    return $"팀장과 연결할 수 없는 팀입니다. ({code})";
                case CommonErrorCodes.TransportError:
                case 15998:
                case 16998:
                    return $"인터넷에 연결할 수 없습니다. ({code})";
                case CommonErrorCodes.Timeout:
                case 15408:
                case 15504:
                case 16408:
                case 16504:
                    return $"서버가 응답하지 않습니다. 잠시 후 다시 시도해 주세요. ({code})";
                case CommonErrorCodes.TooManyRequests:
                case 15429:
                case 16429:
                    return $"요청이 너무 잦습니다. 잠시 후 다시 시도해 주세요. ({code})";
                case CommonErrorCodes.ServiceUnavailable:
                case 15500:
                case 15502:
                case 15503:
                case 16500:
                case 16502:
                case 16503:
                    return $"서버에 문제가 있습니다. 잠시 후 다시 시도해 주세요. ({code})";
                default:
                    return $"서버가 요청을 거절했습니다. ({code})";
            }
        }

        private static string GetSessionMessage(SessionError error)
        {
            switch (error)
            {
                case SessionError.SessionNotFound:
                case SessionError.SessionDeleted:
                    return "없는 팀 코드입니다. 다시 확인해 주세요.";
                case SessionError.RateLimitExceeded:
                    return "요청이 너무 잦습니다. 잠시 후 다시 시도해 주세요.";
                case SessionError.NetworkManagerStartFailed:
                case SessionError.NetworkSetupFailed:
                    return $"게임 연결을 시작하지 못했습니다. ({error})";
                default:
                    return $"알 수 없는 오류가 났습니다. ({error})";
            }
        }
    }
}
