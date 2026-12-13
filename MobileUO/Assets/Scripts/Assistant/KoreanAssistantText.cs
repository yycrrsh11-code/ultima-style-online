using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Assistant
{
    /// <summary>Translates client generated assistant notices without changing commands or packets.</summary>
    internal static class KoreanAssistantText
    {
        private static readonly Dictionary<string, string> Exact = new Dictionary<string, string>
        {
            ["Dismount Blocked"] = "내리기를 할 수 없습니다.",
            ["New target set."] = "새 대상을 지정했습니다.",
            ["New target set"] = "새 대상을 지정했습니다.",
            ["Target Queue Cleared"] = "대상 대기열을 비웠습니다.",
            ["Select Last Target"] = "마지막 대상을 선택하세요.",
            ["Last Target Set"] = "마지막 대상을 지정했습니다.",
            ["Smart Targeting is disabled"] = "스마트 대상 지정이 꺼져 있습니다.",
            ["Target new 'Beneficial Target'"] = "새로운 이로운 대상 지정",
            ["Last Beneficial Target Set"] = "마지막 이로운 대상을 지정했습니다.",
            ["Target new 'Harmful Target'"] = "새로운 해로운 대상 지정",
            ["Last Harmful Target Set"] = "마지막 해로운 대상을 지정했습니다.",
            ["Queued Target Self"] = "자기 자신을 대상 대기열에 추가했습니다.",
            ["Queued Last Target"] = "마지막 대상을 대기열에 추가했습니다.",
            ["No one matching that was found on your screen."] = "화면에서 해당 대상을 찾지 못했습니다.",
            ["Heal Blocked (the target is poisoned)"] = "대상이 중독되어 치료할 수 없습니다.",
            ["Heal blocked (target is poisoned)!"] = "대상이 중독되어 치료할 수 없습니다.",
            ["Server sent new target, canceling internal target."] = "서버에서 새 대상이 지정되어 내부 대상 지정을 취소했습니다.",
            ["No bandages found"] = "붕대를 찾지 못했습니다.",
            ["No backpack found"] = "배낭을 찾지 못했습니다.",
            ["Could NOT find your Backpack"] = "배낭을 찾지 못했습니다.",
            ["You are not mounted."] = "탈것에 타고 있지 않습니다.",
            ["Invalid or inaccessible item."] = "잘못되었거나 사용할 수 없는 아이템입니다.",
            ["Target item to grab"] = "가져올 아이템을 선택하세요.",
            ["Set Grab Item HotBag"] = "아이템 줍기 보조 가방을 선택하세요.",
            ["Grab Item HotBag Set"] = "아이템 줍기 보조 가방을 지정했습니다.",
            ["Running Script"] = "스크립트를 실행합니다.",
            ["Script Ended"] = "스크립트가 종료되었습니다.",
            ["No valid last object present!"] = "최근에 선택한 유효한 대상이 없습니다.",
            ["Use: No object found on Left Hand!"] = "왼손에 사용할 아이템이 없습니다.",
            ["Use: No object found on Right Hand!"] = "오른손에 사용할 아이템이 없습니다.",
            ["AutoLoot Enabled!"] = "자동 전리품 획득을 켰습니다.",
            ["AutoLoot Disabled!"] = "자동 전리품 획득을 껐습니다.",
            ["AutoLoot Enabled"] = "자동 전리품 획득 사용",
            ["AutoLoot Disabled"] = "자동 전리품 획득 해제",
            ["Organizers and Restock agents are not allowed by your server"] = "서버에서 정리 및 보충 기능을 허용하지 않습니다.",
            ["No more items to organize"] = "정리할 아이템이 더 없습니다.",
            ["Source and Destination container not set or invalid"] = "출발 또는 도착 가방이 지정되지 않았거나 올바르지 않습니다.",
            ["Undress bag was not found or out of range, using your backpack instead"] = "옷 벗기용 가방을 찾지 못했거나 거리가 멀어 배낭을 사용합니다.",
            ["You must disarm something before you can arm it"] = "장비를 착용하기 전에 현재 장비를 해제해야 합니다.",
            ["You are not holding anything"] = "손에 든 아이템이 없습니다.",
            ["Drag drop queue is FULL! Please wait"] = "아이템 이동 대기열이 가득 찼습니다. 잠시 기다려 주세요.",
            ["Ignoring action request (already queued)"] = "이미 대기 중인 동작 요청을 건너뜁니다.",
            ["Ping Result:"] = "핑 측정 결과:",
        };

        internal static string Translate(string text)
        {
            if (Exact.TryGetValue(text, out var translated))
                return translated;

            if (text.StartsWith("Requested Target is out of range,", System.StringComparison.Ordinal))
                return "요청한 대상이 사정거리 밖이라 마지막 대상 지정을 실행하지 않았습니다.";
            if (text.StartsWith("Warning: Current target does not allow to target Ground.", System.StringComparison.Ordinal))
                return "현재 대상은 지면 지정을 허용하지 않아 마지막 대상 지정을 실행하지 않았습니다.";
            if (text.StartsWith("No item of type 0x", System.StringComparison.Ordinal))
                return "아이템 종류 0x" + text.Substring("No item of type 0x".Length).Replace(" found!", "을(를) 찾지 못했습니다.");
            if (text.StartsWith("Response: ", System.StringComparison.Ordinal))
                return "응답 시간: " + text.Substring("Response: ".Length);
            if (text.StartsWith("Friend List: Adding ", System.StringComparison.Ordinal))
                return "친구 목록에 추가: " + text.Substring("Friend List: Adding ".Length);

            return text;
        }

        internal static string MessageLanguage(string text)
        {
            return Regex.IsMatch(text, "[가-힣]") ? "KOR" : "ENU";
        }
    }
}
