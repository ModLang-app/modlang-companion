# 변경 이력 / Changelog

## 2026-11-05 보안 수정 / Security fixes
- 서버 주소 저장 시 Uri 파싱으로 검증 (https 또는 로컬호스트만). / Server address is validated by URI parsing (https or localhost only).
- Player.log 마스킹에 IPv4 주소와 이메일 추가. / Player.log masking now also covers IPv4 addresses and e-mail addresses.

## v2.1
- 개인 번역 제공자 24종 프리셋, 기본값은 무료 제공자(Gemini). / 24 provider presets for personal translation; free provider (Gemini) is the default.
- 하루 사용량 기록·남은 양 예상, 한도·429·402 처리, 이어서 번역. / Daily usage tracking and estimate, quota/429/402 handling, resume.

## v2
- 오류 로그(Player.log) 분석: 내 PC에서 마스킹, 미리보기 후 [보내기]. / Player.log analysis: masked locally, preview then Send.
- 원작자 포털 링크. / Author portal links.
- 개인 번역(사용자 본인의 AI 키), 개인 사용 전용. / Personal translation with your own AI key, personal use only.
- 기본 서버를 https://modlang.app 으로 변경, 재동의 요구. / Default server https://modlang.app; consent asked again.

## v1
- 모드 목록 점검 (동의 후에만 전송). / Mod list check (sent only after consent).
- 허락된 번역팩 설치. / Install permitted translation packs.
- 로드 순서 정렬 제안(미리보기 후 적용). / Load-order suggestion (preview, then apply).
