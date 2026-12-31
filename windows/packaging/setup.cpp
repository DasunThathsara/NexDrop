#ifndef UNICODE
#define UNICODE
#endif
#define _UNICODE
#include <windows.h>
#include <string>

bool extract(HINSTANCE instance, int id, const std::wstring& path) {
    HRSRC resource = FindResourceW(instance, MAKEINTRESOURCEW(id), RT_RCDATA);
    if (!resource) return false;
    HGLOBAL loaded = LoadResource(instance, resource);
    DWORD size = SizeofResource(instance, resource), written = 0;
    HANDLE file = CreateFileW(path.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE) return false;
    bool ok = WriteFile(file, LockResource(loaded), size, &written, nullptr) && written == size;
    CloseHandle(file); return ok;
}
int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR, int) {
    if (MessageBoxW(nullptr, L"Install NexDrop 1.2.0 for your Windows account?\n\nNexDrop shares files directly over your local network. No administrator access is required.", L"NexDrop Setup", MB_OKCANCEL | MB_ICONINFORMATION) != IDOK) return 0;
    wchar_t temp[MAX_PATH], unique[MAX_PATH]; GetTempPathW(MAX_PATH, temp); GetTempFileNameW(temp, L"nxd", 0, unique);
    DeleteFileW(unique); if (!CreateDirectoryW(unique, nullptr)) return 1;
    std::wstring folder(unique), zip = folder + L"\\payload.zip", script = folder + L"\\install.ps1";
    if (!extract(instance, 101, zip) || !extract(instance, 102, script)) { MessageBoxW(nullptr, L"Could not extract the installer files.", L"NexDrop Setup", MB_ICONERROR); return 1; }
    wchar_t system[MAX_PATH]; GetSystemDirectoryW(system, MAX_PATH);
    std::wstring powershell = std::wstring(system) + L"\\WindowsPowerShell\\v1.0\\powershell.exe";
    std::wstring command = L"\"" + powershell + L"\" -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + script + L"\" -Payload \"" + zip + L"\"";
    STARTUPINFOW startup{}; startup.cb = sizeof(startup); PROCESS_INFORMATION process{};
    if (!CreateProcessW(powershell.c_str(), &command[0], nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, folder.c_str(), &startup, &process)) return 1;
    CloseHandle(process.hThread); WaitForSingleObject(process.hProcess, INFINITE); DWORD result; GetExitCodeProcess(process.hProcess, &result); CloseHandle(process.hProcess);
    DeleteFileW(zip.c_str()); DeleteFileW(script.c_str()); RemoveDirectoryW(folder.c_str());
    if (result) MessageBoxW(nullptr, L"Installation failed. Close any running NexDrop windows and try again. Check that your account can write to its local Programs folder.", L"NexDrop Setup", MB_ICONERROR);
    else MessageBoxW(nullptr, L"NexDrop is installed. Open it from your desktop or Start menu.\n\nWhen Windows Firewall asks, allow access on Private networks to discover and receive files.", L"NexDrop Setup", MB_ICONINFORMATION);
    return static_cast<int>(result);
}
