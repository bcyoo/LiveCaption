# LiveCaption

음성 스트림을 교체하는 동안 자막과 사용량이 중복되는지 확인합니다.

**C# · WPF · gRPC · ASP.NET Core · REST · SQLite**

[Windows x64 다운로드](https://github.com/bcyoo/LiveCaption/releases/latest)　·　[설계와 동작 원리](docs/design.md)　·　[테스트 코드](src/Checks.cs)

![합성 오디오의 피크, 자막, 연결 번호, 확정 문장과 누적 문자 수를 표시한 화면](docs/preview.png)

## 직접 확인하기

1. 기본 데모는 합성 PCM을 로컬 서버로 보내고 미리 작성된 한국어 자막과 영어 번역을 받습니다.
2. **연결 교체**를 문장 중간에 누릅니다. 세션 번호가 바뀌어도 확정된 문장과 글자 수는 한 번씩만 증가합니다.
3. **무음 전송**을 누르면 오디오 피크가 내려갑니다. 모의 자막은 입력 음량과 독립적으로 진행합니다.
4. **WAV 파일 인식**은 설치된 Windows 음성 인식기로 선택한 파일의 첫 발화를 읽는 별도 경로입니다. 한국어 인식기를 우선 사용합니다. 파일은 로컬에서만 처리합니다.

## 검증 결과

100ms PCM 블록 180개를 보내고 첫 연결을 포함해 스트림 4개를 사용했습니다. 확정 문장 6개의 번역과 누적 문자 수를 대조했습니다. 동시에 들어오는 교체 요청 6개도 순서대로 처리합니다.

기본 데모의 인식·번역은 고정된 예문을 사용합니다. WAV 모드에서 표시한 실제 인식 결과는 데모 번역이나 사용량에 포함하지 않습니다. SQLite 데이터는 앱 종료 시 사라집니다.

## 실행

Windows x64와 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)이 필요합니다. ASP.NET Core Runtime 8(x64)도 필요합니다. 기본 모의 데모는 클라우드 계정이나 마이크를 사용하지 않습니다.

[Releases](https://github.com/bcyoo/LiveCaption/releases)에서 ZIP을 받아 압축을 푼 다음 `LiveCaption.exe`를 실행합니다. 서명되지 않은 개인 프로젝트이며 실행 파일과 지원 파일은 같은 폴더에 둡니다.

## 소스에서 빌드하기

Windows x64, PowerShell 7, .NET SDK 8 이상을 사용합니다. ASP.NET Core 8 런타임. 파일 인식 시험에는 Windows 언어별 음성 인식기가 추가로 필요합니다.

```powershell
git clone https://github.com/bcyoo/LiveCaption.git
cd LiveCaption
pwsh -File ./build.ps1 -Check -Run
```

| 옵션 | 동작 |
| --- | --- |
| `-Check` | 입력 순번 180개, 자동·수동 연결 전환, 무음, 최종 번역 중복, 여러 기기 누적값과 지연 도착 요청 검증 |
| `-Run` | 데스크톱 앱 시작 |
| `-Snapshot` | 예제 데이터로 README의 미리보기 PNG 다시 생성 |
| `-Publish` | out 폴더에 Windows x64 배포 파일 생성 |

## 코드 읽는 순서

[스트림 전환](engine/StreamSession.cs) · [모의 서버](engine/FixtureServer.cs) · [집계 트랜잭션](engine/Ledger.cs) · [WAV 처리](src/Workspace.cs)

[화면 구성](src/Dashboard.xaml) · [상태와 명령](src/Workspace.cs) · [변경 이력](CHANGELOG.md)
