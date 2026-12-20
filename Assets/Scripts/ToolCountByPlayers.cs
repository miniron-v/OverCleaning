using System;
using Unity.Netcode;
using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 인원수에 맞춰 청소 도구 수를 정한다. 씬에는 4인 기준으로 다 놓아 두고 남는 것을 숨긴다.
    ///
    /// 인원수만큼 도구 종류를 앞에서부터 돌아가며 하나씩 나눠 주되, 종류마다 적어도 하나는 둔다.
    /// 예) 청소기만: 1, 2, 3, 4개. 청소기+물걸레: 1+1, 1+1, 2+1, 2+2.
    ///
    /// 인원은 서버가 세어 스폰 때 함께 내려 주고, 숨기기는 기기마다 각자 한다.
    /// 숨긴 도구는 아무도 건드릴 수 없어 상태가 바뀌지 않으므로 따로 디스폰하지 않는다.
    /// </summary>
    public sealed class ToolCountByPlayers : NetworkBehaviour
    {
        [Serializable]
        private struct ToolGroup
        {
            [Tooltip("같은 종류의 도구들. 앞에서부터 남긴다.")]
            public GameObject[] Tools;
        }

        [Tooltip("도구 종류들. 앞 종류부터 하나씩 더 받으므로 주 도구를 맨 앞에 둔다.")]
        [SerializeField] private ToolGroup[] _toolGroups = new ToolGroup[0];

        private readonly NetworkVariable<int> _playerCount = new NetworkVariable<int>(1);

        public override void OnNetworkSpawn()
        {
            if (IsServer)
                _playerCount.Value = NetworkManager.ConnectedClientsIds.Count;
            ShowToolsFor(_playerCount.Value);
        }

        private void ShowToolsFor(int playerCount)
        {
            for (int groupIndex = 0; groupIndex < _toolGroups.Length; groupIndex++)
            {
                // 인원을 종류마다 돌아가며 나눌 때 이 종류가 받는 몫.
                int keptCount = Mathf.Max(1,
                    Mathf.CeilToInt((playerCount - groupIndex) / (float)_toolGroups.Length));
                GameObject[] tools = _toolGroups[groupIndex].Tools;
                for (int toolIndex = 0; toolIndex < tools.Length; toolIndex++)
                    tools[toolIndex].SetActive(toolIndex < keptCount);
            }
        }
    }
}
