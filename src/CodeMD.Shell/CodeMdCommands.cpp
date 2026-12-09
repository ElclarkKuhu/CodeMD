#include "CodeMdCommands.h"

extern HINSTANCE g_hInstance;

namespace
{
    HRESULT CopyStringCoTaskMem(const wchar_t* src, LPWSTR* dst)
    {
        if (!dst) return E_POINTER;
        return SHStrDupW(src, dst);
    }

    std::wstring QuoteArg(const std::wstring& arg)
    {
        std::wstring out = L"\"";
        for (wchar_t c : arg)
        {
            if (c == L'\"') out += L"\\\"";
            else out += c;
        }
        out += L"\"";
        return out;
    }

    class EnumCommands final :
        public Microsoft::WRL::RuntimeClass<
            Microsoft::WRL::RuntimeClassFlags<Microsoft::WRL::ClassicCom>,
            IEnumExplorerCommand>
    {
    public:
        explicit EnumCommands(std::vector<Microsoft::WRL::ComPtr<IExplorerCommand>> items)
            : m_items(std::move(items)) {}

        IFACEMETHODIMP Next(ULONG celt, IExplorerCommand** pUICommand, ULONG* pceltFetched) override
        {
            ULONG fetched = 0;
            while (fetched < celt && m_index < m_items.size())
            {
                m_items[m_index].CopyTo(&pUICommand[fetched]);
                ++m_index;
                ++fetched;
            }
            if (pceltFetched) *pceltFetched = fetched;
            return (fetched == celt) ? S_OK : S_FALSE;
        }

        IFACEMETHODIMP Skip(ULONG celt) override
        {
            m_index = (m_index + celt <= m_items.size()) ? m_index + celt : m_items.size();
            return S_OK;
        }

        IFACEMETHODIMP Reset() override
        {
            m_index = 0;
            return S_OK;
        }

        IFACEMETHODIMP Clone(IEnumExplorerCommand** ppenum) override
        {
            auto clone = Microsoft::WRL::Make<EnumCommands>(m_items);
            clone->m_index = m_index;
            return clone.CopyTo(ppenum);
        }

    private:
        std::vector<Microsoft::WRL::ComPtr<IExplorerCommand>> m_items;
        size_t m_index = 0;
    };
}

// ---------------------------------------------------------------------------
// CodeMdSubCommand
// ---------------------------------------------------------------------------
CodeMdSubCommand::CodeMdSubCommand(CodeMdVerb verb, Microsoft::WRL::ComPtr<IUnknown> site)
    : m_verb(verb), m_site(std::move(site))
{
}

IFACEMETHODIMP CodeMdSubCommand::GetTitle(IShellItemArray*, LPWSTR* ppszName)
{
    switch (m_verb)
    {
    case CodeMdVerb::CopyMarkdown:    return CopyStringCoTaskMem(L"Copy as Markdown", ppszName);
    case CodeMdVerb::CopyXml:         return CopyStringCoTaskMem(L"Copy as XML", ppszName);
    case CodeMdVerb::OpenQuickPicker: return CopyStringCoTaskMem(L"Open Quick Picker...", ppszName);
    default:                          return E_UNEXPECTED;
    }
}

IFACEMETHODIMP CodeMdSubCommand::GetIcon(IShellItemArray*, LPWSTR* ppszIcon)
{
    *ppszIcon = nullptr;
    return E_NOTIMPL;
}

IFACEMETHODIMP CodeMdSubCommand::GetToolTip(IShellItemArray*, LPWSTR* ppszInfotip)
{
    *ppszInfotip = nullptr;
    return E_NOTIMPL;
}

IFACEMETHODIMP CodeMdSubCommand::GetCanonicalName(GUID* pguidCommandName)
{
    if (!pguidCommandName) return E_POINTER;
    *pguidCommandName = GUID_NULL;
    return S_OK;
}

IFACEMETHODIMP CodeMdSubCommand::GetState(IShellItemArray*, BOOL, EXPCMDSTATE* pCmdState)
{
    *pCmdState = ECS_ENABLED;
    return S_OK;
}

IFACEMETHODIMP CodeMdSubCommand::GetFlags(EXPCMDFLAGS* pFlags)
{
    *pFlags = ECF_DEFAULT;
    return S_OK;
}

IFACEMETHODIMP CodeMdSubCommand::EnumSubCommands(IEnumExplorerCommand** ppEnum)
{
    *ppEnum = nullptr;
    return E_NOTIMPL;
}

IFACEMETHODIMP CodeMdSubCommand::Invoke(IShellItemArray* psiItemArray, IBindCtx*)
{
    auto targets = CollectTargetPaths(psiItemArray);
    if (targets.empty())
        return S_OK;

    const std::wstring dir = GetModuleDirectory();
    std::wstring exePath;
    std::vector<std::wstring> args;

    // Avoid Windows 32,767-char CreateProcess limit on large multi-selections
    size_t estimatedChars = 0;
    for (const auto& t : targets) estimatedChars += t.size() + 3;

    if (estimatedChars > 8192)
    {
        wchar_t tempDir[MAX_PATH]{};
        GetTempPathW(MAX_PATH, tempDir);
        std::filesystem::path rspDir = std::filesystem::path(tempDir) / L"CodeMD";
        std::error_code ec;
        std::filesystem::create_directories(rspDir, ec);

        GUID guid{};
        CoCreateGuid(&guid);
        wchar_t guidStr[64]{};
        StringFromGUID2(guid, guidStr, 64);
        std::filesystem::path rspPath = rspDir / (std::wstring(L"targets_") + guidStr + L".rsp");

        std::wofstream out(rspPath);
        for (const auto& t : targets) out << t << L"\n";
        out.close();

        args.push_back(L"--paths-file");
        args.push_back(rspPath.wstring());
    }
    else
    {
        for (const auto& t : targets) args.push_back(t);
    }

    switch (m_verb)
    {
    case CodeMdVerb::CopyMarkdown:
        exePath = (std::filesystem::path(dir) / L"codemd.exe").wstring();
        args.push_back(L"--copy");
        args.push_back(L"--toast");
        break;
    case CodeMdVerb::CopyXml:
        exePath = (std::filesystem::path(dir) / L"codemd.exe").wstring();
        args.push_back(L"--copy");
        args.push_back(L"--format");
        args.push_back(L"xml");
        args.push_back(L"--toast");
        break;
    case CodeMdVerb::OpenQuickPicker:
        exePath = (std::filesystem::path(dir) / L"CodeMD.App.exe").wstring();
        break;
    }

    return LaunchProcess(exePath, args);
}

std::vector<std::wstring> CodeMdSubCommand::CollectTargetPaths(IShellItemArray* psiItemArray) const
{
    std::vector<std::wstring> paths;

    if (psiItemArray)
    {
        DWORD count = 0;
        if (SUCCEEDED(psiItemArray->GetCount(&count)) && count > 0)
        {
            for (DWORD i = 0; i < count; ++i)
            {
                Microsoft::WRL::ComPtr<IShellItem> item;
                if (SUCCEEDED(psiItemArray->GetItemAt(i, &item)))
                {
                    PWSTR rawPath = nullptr;
                    if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &rawPath)) && rawPath)
                    {
                        paths.emplace_back(rawPath);
                        CoTaskMemFree(rawPath);
                    }
                }
            }
            return paths;
        }
    }

    // Directory Background invocation: resolve current folder via IObjectWithSite -> IFolderView2
    if (m_site)
    {
        Microsoft::WRL::ComPtr<IServiceProvider> sp;
        if (SUCCEEDED(m_site.As(&sp)))
        {
            Microsoft::WRL::ComPtr<IFolderView2> folderView;
            if (SUCCEEDED(sp->QueryService(SID_SFolderView, IID_PPV_ARGS(&folderView))))
            {
                Microsoft::WRL::ComPtr<IPersistFolder2> persistFolder;
                if (SUCCEEDED(folderView->GetFolder(IID_PPV_ARGS(&persistFolder))))
                {
                    PIDLIST_ABSOLUTE pidl = nullptr;
                    if (SUCCEEDED(persistFolder->GetCurFolder(&pidl)) && pidl)
                    {
                        wchar_t folderPath[MAX_PATH]{};
                        if (SHGetPathFromIDListW(pidl, folderPath))
                        {
                            paths.emplace_back(folderPath);
                        }
                        CoTaskMemFree(pidl);
                    }
                }
            }
        }
    }

    return paths;
}

std::wstring CodeMdSubCommand::GetModuleDirectory()
{
    wchar_t modulePath[MAX_PATH]{};
    GetModuleFileNameW(g_hInstance, modulePath, MAX_PATH);
    return std::filesystem::path(modulePath).parent_path().wstring();
}

HRESULT CodeMdSubCommand::LaunchProcess(const std::wstring& exePath, const std::vector<std::wstring>& args)
{
    std::wstring cmdLine = QuoteArg(exePath);
    for (const auto& a : args)
    {
        cmdLine += L" ";
        cmdLine += QuoteArg(a);
    }

    STARTUPINFOW si{};
    si.cb = sizeof(si);
    si.dwFlags = STARTF_USESHOWWINDOW;
    si.wShowWindow = SW_HIDE;

    PROCESS_INFORMATION pi{};
    std::vector<wchar_t> mutableCmd(cmdLine.begin(), cmdLine.end());
    mutableCmd.push_back(L'\0');

    BOOL ok = CreateProcessW(
        exePath.c_str(),
        mutableCmd.data(),
        nullptr,
        nullptr,
        FALSE,
        CREATE_NO_WINDOW,
        nullptr,
        nullptr,
        &si,
        &pi);

    if (!ok)
        return HRESULT_FROM_WIN32(GetLastError());

    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    return S_OK;
}

// ---------------------------------------------------------------------------
// CodeMdRootCommand (Cascading Top-Level Menu)
// ---------------------------------------------------------------------------
IFACEMETHODIMP CodeMdRootCommand::GetTitle(IShellItemArray*, LPWSTR* ppszName)
{
    return CopyStringCoTaskMem(L"CodeMD", ppszName);
}

IFACEMETHODIMP CodeMdRootCommand::GetIcon(IShellItemArray*, LPWSTR* ppszIcon)
{
    wchar_t modulePath[MAX_PATH]{};
    GetModuleFileNameW(g_hInstance, modulePath, MAX_PATH);
    std::wstring iconPath = (std::filesystem::path(modulePath).parent_path() / L"Assets" / L"CodeMD-Monochrome.ico").wstring();
    return CopyStringCoTaskMem(iconPath.c_str(), ppszIcon);
}

IFACEMETHODIMP CodeMdRootCommand::GetToolTip(IShellItemArray*, LPWSTR* ppszInfotip)
{
    return CopyStringCoTaskMem(L"Pack source files into clean LLM context", ppszInfotip);
}

IFACEMETHODIMP CodeMdRootCommand::GetCanonicalName(GUID* pguidCommandName)
{
    if (!pguidCommandName) return E_POINTER;
    *pguidCommandName = CLSID_CodeMdRootCommand;
    return S_OK;
}

IFACEMETHODIMP CodeMdRootCommand::GetState(IShellItemArray*, BOOL, EXPCMDSTATE* pCmdState)
{
    *pCmdState = ECS_ENABLED;
    return S_OK;
}

IFACEMETHODIMP CodeMdRootCommand::Invoke(IShellItemArray*, IBindCtx*)
{
    return S_OK;
}

IFACEMETHODIMP CodeMdRootCommand::GetFlags(EXPCMDFLAGS* pFlags)
{
    *pFlags = ECF_HASSUBCOMMANDS;
    return S_OK;
}

IFACEMETHODIMP CodeMdRootCommand::EnumSubCommands(IEnumExplorerCommand** ppEnum)
{
    std::vector<Microsoft::WRL::ComPtr<IExplorerCommand>> subCommands;
    subCommands.push_back(Microsoft::WRL::Make<CodeMdSubCommand>(CodeMdVerb::CopyMarkdown, m_site));
    subCommands.push_back(Microsoft::WRL::Make<CodeMdSubCommand>(CodeMdVerb::CopyXml, m_site));
    subCommands.push_back(Microsoft::WRL::Make<CodeMdSubCommand>(CodeMdVerb::OpenQuickPicker, m_site));

    auto enumerator = Microsoft::WRL::Make<EnumCommands>(std::move(subCommands));
    return enumerator.CopyTo(ppEnum);
}

IFACEMETHODIMP CodeMdRootCommand::SetSite(IUnknown* pUnkSite)
{
    m_site = pUnkSite;
    return S_OK;
}

IFACEMETHODIMP CodeMdRootCommand::GetSite(REFIID riid, void** ppvSite)
{
    if (!m_site) return E_FAIL;
    return m_site.CopyTo(riid, ppvSite);
}
