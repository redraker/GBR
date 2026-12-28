using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using GatherBuddy.CustomInfo;
using GatherBuddy.Helpers;
using GatherBuddy.Plugin;
using Newtonsoft.Json;
using System.Collections.Generic;
using System.Numerics;

namespace GatherBuddy.AutoGather
{
    public static class AutoGatherUI
    {
        public static void DrawDebugTables()
        {
            if (ImGui.Button("클립보드에서 노드 오프셋 가져오기"))
            {
                var settings = new JsonSerializerSettings();
                var text = RebornUI.Ui.ReadClipboard();
                var vectors = JsonConvert.DeserializeObject<List<OffsetPair>>(text, settings) ?? [];
                foreach (var offset in vectors)
                {
                    WorldData.NodeOffsets[offset.Original] = offset.Offset;
                    GatherBuddy.Log.Information($"오프셋 {offset}을(를) 사전에 추가했습니다");
                }
                WorldData.SaveOffsetsToFile();
                GatherBuddy.Log.Information("가져오기 완료");
            }
            ImGui.SameLine();
            if (ImGui.Button("노드 오프셋을 클립보드로 내보내기"))
            {
                var settings = new JsonSerializerSettings();
                var offsets = new List<OffsetPair>(WorldData.NodeOffsets.Count);
                foreach (var (original, offset) in WorldData.NodeOffsets)
                {
                    offsets.Add(new OffsetPair(original, offset));
                }

                var offsetString = JsonConvert.SerializeObject(offsets, Formatting.Indented, settings);
                ImGui.SetClipboardText(offsetString);
                GatherBuddy.Log.Information("노드 오프셋을 클립보드에 내보냈습니다");
            }
            // First column: Nearby nodes table
            if (ImGui.BeginTable("##nearbyNodesTable", 7, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable))
            {
                ImGui.TableSetupColumn("이름");
                ImGui.TableSetupColumn("대상 지정 가능");
                ImGui.TableSetupColumn("노드 ID");
                ImGui.TableSetupColumn("위치");
                ImGui.TableSetupColumn("거리");
                ImGui.TableSetupColumn("자동 오프셋");
                ImGui.TableSetupColumn("동작");

                ImGui.TableHeadersRow();

                var playerPosition = Player.Object?.Position ?? Vector3.Zero;
                var nearbyNodes = new List<(IGameObject Node, float Distance, int Index)>();
                foreach (var obj in Dalamud.Objects)
                {
                    if (obj.ObjectKind == ObjectKind.GatheringPoint)
                    {
                        nearbyNodes.Add((obj, Vector3.Distance(obj.Position, playerPosition), nearbyNodes.Count));
                    }
                }

                nearbyNodes.Sort(static (lhs, rhs) =>
                {
                    var order = lhs.Distance.CompareTo(rhs.Distance);
                    return order != 0 ? order : lhs.Index.CompareTo(rhs.Index);
                });
                foreach (var (node, _, _) in nearbyNodes)
                {
                    ImGui.TableNextRow();
                    ImGui.TableSetColumnIndex(0);
                    ImGui.Text(node.Name.ToString());
                    ImGui.TableSetColumnIndex(1);
                    ImGui.Text(node.IsTargetable ? "예" : "아니요");
                    ImGui.TableSetColumnIndex(2);
                    ImGui.Text(node.BaseId.ToString());
                    ImGui.TableSetColumnIndex(3);
                    ImGui.Text(node.Position.ToString());
                    ImGui.TableSetColumnIndex(4);
                    var distance = Vector3.Distance(playerPosition, node.Position);
                    ImGui.Text(distance.ToString());
                    ImGui.TableSetColumnIndex(5);
                    var autoOffsetCount = AutoOffsets.GetOffsetCount(node.BaseId, node.Position);
                    ImGui.Text(autoOffsetCount.ToString());
                    ImGui.TableSetColumnIndex(6);

                    var territoryId = Dalamud.ClientState.TerritoryType;
                    var isBlacklisted = GatherBuddy.Config.AutoGatherConfig.BlacklistedNodesByTerritoryId.TryGetValue(territoryId, out var list)
                     && list.Contains(node.Position);

                    if (isBlacklisted && list != null)
                    {
                        if (ImGui.Button($"차단 해제##{node.Position}"))
                        {
                            list.Remove(node.Position);
                            if (list.Count == 0)
                            {
                                GatherBuddy.Config.AutoGatherConfig.BlacklistedNodesByTerritoryId.Remove(territoryId);
                            }

                            GatherBuddy.Config.Save();
                        }
                    }
                    else
                    {
                        if (ImGui.Button($"차단##{node.Position}"))
                        {
                            if (list == null)
                            {
                                list = [];
                                GatherBuddy.Config.AutoGatherConfig.BlacklistedNodesByTerritoryId[territoryId] = list;
                            }

                            list.Add(node.Position);
                            GatherBuddy.Config.Save();
                        }
                    }

                    if (ImGui.Button($"이동##{node.Position}"))
                    {
                        if (GatherBuddy.AutoGather.Enabled)
                        {
                            Communicator.PrintError("[GatherBuddyReborn] 자동 채집이 활성화되어 있어 이동할 수 없습니다.");
                            return;
                        }
                        //VNavmesh_IPCSubscriber.Nav_PathfindCancelAll();
                        Navigation.Path.Stop();
                        Navigation.SimpleMove.PathfindAndMoveTo(node.Position, GatherBuddy.AutoGather.ShouldFly(node.Position));
                    }

                    if (WorldData.NodeOffsets.TryGetValue(node.Position, out var offset))
                    {
                        if (ImGui.Button($"오프셋 제거##{node.Position}"))
                        {
                            WorldData.NodeOffsets.Remove(node.Position);
                            WorldData.SaveOffsetsToFile();
                        }
                        ImGui.Text(offset.ToString());
                        if (ImGui.Button($"오프셋 위치로 이동##{node.Position}"))
                        {
                            if (GatherBuddy.AutoGather.Enabled)
                            {
                                Communicator.PrintError("[GatherBuddyReborn] 자동 채집이 활성화되어 있어 이동할 수 없습니다.");
                                return;
                            }
                            //VNavmesh_IPCSubscriber.Nav_PathfindCancelAll();
                            Navigation.Path.Stop();
                            Navigation.SimpleMove.PathfindAndMoveTo(offset, GatherBuddy.AutoGather.ShouldFly(offset));
                        }
                    }
                    else
                    {
                        if (ImGui.Button($"오프셋 추가##{node.Position}"))
                        {
                            WorldData.AddOffset(node.Position, playerPosition);
                        }
                        ImGui.Text(playerPosition.ToString());
                    }

                }

                ImGui.EndTable();
            }
        }

        /// <summary>
        /// Extension method to convert the string to Proper Case.
        /// </summary>
        /// <param name="입력">The string input.</param>
        /// <returns>The string in Proper Case.</returns>
        public static string ToProperCase(this string input)
        {
            return System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(input.ToLower());
        }
    }
}

