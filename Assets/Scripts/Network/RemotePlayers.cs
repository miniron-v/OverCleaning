using System.Collections.Generic;
using Unity.Netcode;

namespace OverCleaning.Network
{
    /// <summary>이 기기가 아닌 다른 사람들의 플레이어 오브젝트. 남의 캐릭터를 이 화면에 어떻게 그릴지 정할 때 쓴다.</summary>
    public static class RemotePlayers
    {
        /// <summary>스폰된 오브젝트 가운데 다른 사람의 플레이어만 result에 담는다. 매 프레임 불리므로 목록은 부르는 쪽이 들고 있는다.</summary>
        public static void Collect(NetworkManager manager, List<NetworkObject> result)
        {
            result.Clear();
            foreach (NetworkObject spawned in manager.SpawnManager.SpawnedObjectsList)
            {
                if (spawned.IsPlayerObject && !spawned.IsOwner)
                    result.Add(spawned);
            }
        }
    }
}
