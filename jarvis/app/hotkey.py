"""Raccourcis globaux : appui maintenu sur Ctrl+Alt+Espace pour parler.

Un crochet clavier bas niveau permet de distinguer l'appui du relâchement
(indispensable pour le push-to-talk) et fonctionne même quand la boule n'a pas
le focus.
"""

from __future__ import annotations

import ctypes
from ctypes import wintypes

from PyQt6.QtCore import QThread, pyqtSignal

WH_KEYBOARD_LL = 13
WM_KEYDOWN = 0x0100
WM_KEYUP = 0x0101
WM_SYSKEYDOWN = 0x0104
WM_SYSKEYUP = 0x0105
WM_QUIT = 0x0012

VK_CONTROL = 0x11
VK_MENU = 0x12
VK_SPACE = 0x20
VK_S = 0x53


class KBDLLHOOKSTRUCT(ctypes.Structure):
    _fields_ = [
        ("vkCode", wintypes.DWORD),
        ("scanCode", wintypes.DWORD),
        ("flags", wintypes.DWORD),
        ("time", wintypes.DWORD),
        ("dwExtraInfo", ctypes.POINTER(ctypes.c_ulong)),
    ]


HOOKPROC = ctypes.WINFUNCTYPE(
    ctypes.c_ssize_t, ctypes.c_int, ctypes.c_size_t, ctypes.POINTER(KBDLLHOOKSTRUCT)
)


class HotkeyThread(QThread):
    talk_started = pyqtSignal()
    talk_stopped = pyqtSignal()
    emergency = pyqtSignal()
    failed = pyqtSignal(str)

    def __init__(self, parent=None) -> None:
        super().__init__(parent)
        self._thread_id = 0
        self._held = False
        self._proc = None

    def run(self) -> None:  # noqa: D102
        user32 = ctypes.WinDLL("user32", use_last_error=True)
        kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
        user32.CallNextHookEx.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_size_t, ctypes.c_ssize_t]
        user32.CallNextHookEx.restype = ctypes.c_ssize_t
        user32.SetWindowsHookExW.argtypes = [ctypes.c_int, HOOKPROC, ctypes.c_void_p, wintypes.DWORD]
        user32.SetWindowsHookExW.restype = ctypes.c_void_p
        user32.UnhookWindowsHookEx.argtypes = [ctypes.c_void_p]
        user32.UnhookWindowsHookEx.restype = wintypes.BOOL
        user32.GetMessageW.argtypes = [ctypes.POINTER(wintypes.MSG), ctypes.c_void_p, wintypes.UINT, wintypes.UINT]
        user32.GetMessageW.restype = ctypes.c_int
        user32.TranslateMessage.argtypes = [ctypes.POINTER(wintypes.MSG)]
        user32.DispatchMessageW.argtypes = [ctypes.POINTER(wintypes.MSG)]
        user32.DispatchMessageW.restype = ctypes.c_ssize_t
        user32.GetAsyncKeyState.argtypes = [ctypes.c_int]
        user32.GetAsyncKeyState.restype = ctypes.c_short
        self._thread_id = int(kernel32.GetCurrentThreadId())

        def down(vk: int) -> bool:
            return bool(user32.GetAsyncKeyState(vk) & 0x8000)

        def hook(n_code, w_param, l_param):  # noqa: ANN001
            if n_code == 0:
                try:
                    vk = int(l_param.contents.vkCode)
                    pressed = w_param in (WM_KEYDOWN, WM_SYSKEYDOWN)
                    released = w_param in (WM_KEYUP, WM_SYSKEYUP)
                    ctrl_alt = down(VK_CONTROL) and down(VK_MENU)
                    if ctrl_alt and vk == VK_SPACE:
                        if pressed and not self._held:
                            self._held = True
                            self.talk_started.emit()
                        elif released and self._held:
                            self._held = False
                            self.talk_stopped.emit()
                        return 1
                    if ctrl_alt and vk == VK_S and pressed:
                        self.emergency.emit()
                        return 1
                except Exception:  # noqa: BLE001 - jamais bloquer le clavier
                    pass
            address = ctypes.cast(l_param, ctypes.c_void_p).value or 0
            return user32.CallNextHookEx(None, n_code, w_param, address)

        self._proc = HOOKPROC(hook)
        hook_handle = user32.SetWindowsHookExW(WH_KEYBOARD_LL, self._proc, None, 0)
        if not hook_handle:
            self.failed.emit("Impossible d'installer le raccourci clavier global.")
            return

        message = wintypes.MSG()
        try:
            while True:
                result = user32.GetMessageW(ctypes.byref(message), None, 0, 0)
                if result <= 0:
                    break
                user32.TranslateMessage(ctypes.byref(message))
                user32.DispatchMessageW(ctypes.byref(message))
        finally:
            user32.UnhookWindowsHookEx(hook_handle)
            self._thread_id = 0

    def stop(self) -> None:
        self._held = False
        if self._thread_id:
            user32 = ctypes.WinDLL("user32")
            user32.PostThreadMessageW(self._thread_id, WM_QUIT, 0, 0)
