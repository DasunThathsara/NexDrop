#ifndef UNICODE
#define UNICODE
#endif
#define _UNICODE
#include <windows.h>
#include <string>

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int) {
    wchar_t path[32768]; GetModuleFileNameW(nullptr, path, 32768);
    std::wstring dir(path); dir = dir.substr(0, dir.find_last_of(L"\\"));
    std::wstring runtime = dir + L"\\.runtime\\dotnet.exe";
    std::wstring command = L"\"" + runtime + L"\" \"" + dir + L"\\NexDrop.dll\"";
    STARTUPINFOW startup{}; startup.cb = sizeof(startup); PROCESS_INFORMATION process{};
    if (!CreateProcessW(runtime.c_str(), &command[0], nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, dir.c_str(), &startup, &process)) {
        MessageBoxW(nullptr, L"NexDrop could not start. Reinstall NexDrop or extract the entire portable ZIP before launching.", L"NexDrop", MB_ICONERROR); return 1;
    }
    CloseHandle(process.hThread); WaitForSingleObject(process.hProcess, INFINITE);
    DWORD result = 0; GetExitCodeProcess(process.hProcess, &result); CloseHandle(process.hProcess);
    if (result) MessageBoxW(nullptr, L"NexDrop exited unexpectedly. Please restart the app.", L"NexDrop", MB_ICONERROR);
    return static_cast<int>(result);
}
