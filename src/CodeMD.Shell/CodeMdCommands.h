#pragma once
#include "pch.h"

// CLSID for CodeMD top-level cascading IExplorerCommand:
// {8F4E2D1A-9C3B-4A7E-B610-5E2C9A4F1020}
constexpr CLSID CLSID_CodeMdRootCommand =
    { 0x8f4e2d1a, 0x9c3b, 0x4a7e, { 0xb6, 0x10, 0x5e, 0x2c, 0x9a, 0x4f, 0x10, 0x20 } };

enum class CodeMdVerb
{
    CopyMarkdown,
    CopyXml,
    OpenQuickPicker
};

class CodeMdSubCommand final :
    public Microsoft::WRL::RuntimeClass<
        Microsoft::WRL::RuntimeClassFlags<Microsoft::WRL::ClassicCom>,
        IExplorerCommand>
{
public:
    CodeMdSubCommand(CodeMdVerb verb, Microsoft::WRL::ComPtr<IUnknown> site);

    // IExplorerCommand
    IFACEMETHODIMP GetTitle(IShellItemArray* psiItemArray, LPWSTR* ppszName) override;
    IFACEMETHODIMP GetIcon(IShellItemArray* psiItemArray, LPWSTR* ppszIcon) override;
    IFACEMETHODIMP GetToolTip(IShellItemArray* psiItemArray, LPWSTR* ppszInfotip) override;
    IFACEMETHODIMP GetCanonicalName(GUID* pguidCommandName) override;
    IFACEMETHODIMP GetState(IShellItemArray* psiItemArray, BOOL fOkToBeSlow, EXPCMDSTATE* pCmdState) override;
    IFACEMETHODIMP Invoke(IShellItemArray* psiItemArray, IBindCtx* pbc) override;
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* pFlags) override;
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** ppEnum) override;

private:
    std::vector<std::wstring> CollectTargetPaths(IShellItemArray* psiItemArray) const;
    static std::wstring GetModuleDirectory();
    static HRESULT LaunchProcess(const std::wstring& exePath, const std::vector<std::wstring>& args);

    CodeMdVerb m_verb;
    Microsoft::WRL::ComPtr<IUnknown> m_site;
};

class CodeMdRootCommand final :
    public Microsoft::WRL::RuntimeClass<
        Microsoft::WRL::RuntimeClassFlags<Microsoft::WRL::ClassicCom>,
        IExplorerCommand,
        IObjectWithSite>
{
public:
    // IExplorerCommand
    IFACEMETHODIMP GetTitle(IShellItemArray* psiItemArray, LPWSTR* ppszName) override;
    IFACEMETHODIMP GetIcon(IShellItemArray* psiItemArray, LPWSTR* ppszIcon) override;
    IFACEMETHODIMP GetToolTip(IShellItemArray* psiItemArray, LPWSTR* ppszInfotip) override;
    IFACEMETHODIMP GetCanonicalName(GUID* pguidCommandName) override;
    IFACEMETHODIMP GetState(IShellItemArray* psiItemArray, BOOL fOkToBeSlow, EXPCMDSTATE* pCmdState) override;
    IFACEMETHODIMP Invoke(IShellItemArray* psiItemArray, IBindCtx* pbc) override;
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* pFlags) override;
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** ppEnum) override;

    // IObjectWithSite
    IFACEMETHODIMP SetSite(IUnknown* pUnkSite) override;
    IFACEMETHODIMP GetSite(REFIID riid, void** ppvSite) override;

private:
    Microsoft::WRL::ComPtr<IUnknown> m_site;
};
