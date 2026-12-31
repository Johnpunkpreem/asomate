# Code signing policy / Política de firma

[Español](#español)

**Status:** the Windows programs are **not signed yet**. The project has applied to SignPath Foundation and is waiting for a reply.
This policy will apply to signed releases once the application is approved.

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

**What is signed:** only `Asomate.exe` and `AsomateWebcam.exe`, built from this repository by
[GitHub Actions](.github/workflows/windows.yml). The Android app uses its own key and is not part of this policy.

**Team roles**

- Authors (committers): [Johnpunkpreem](https://github.com/Johnpunkpreem)
- Reviewers: [Johnpunkpreem](https://github.com/Johnpunkpreem). Changes from anyone else are reviewed before they are accepted.
- Approvers: [Johnpunkpreem](https://github.com/Johnpunkpreem). Every signing request is approved by hand.

**Privacy:** this program will not transfer any information to other networked systems unless specifically requested by the
user or the person installing or operating it. Details: [privacy policy](PRIVACIDAD.md#english).

**Changes to the system:** the programs can start with Windows (it can be turned off), and Asómate Webcam asks for administrator
permission to add one firewall rule for the local network. [How to uninstall](DESINSTALAR.md#english).

**Report a problem** with a signed file: [open an issue](https://github.com/Johnpunkpreem/asomate/issues).

---

## Español

**Estado:** los programas de Windows **todavía no están firmados**. El proyecto ya envió su solicitud a SignPath Foundation y espera respuesta.
Esta política se aplicará a las versiones firmadas cuando la aprueben.

Firma de código gratuita de [SignPath.io](https://about.signpath.io), con certificado de [SignPath Foundation](https://signpath.org).

- **Qué se firma:** solo `Asomate.exe` y `AsomateWebcam.exe`, compilados desde este repositorio por
  [GitHub Actions](.github/workflows/windows.yml). La app de Android usa su propia clave.
- **Autor, revisor y aprobador:** [Johnpunkpreem](https://github.com/Johnpunkpreem). Los cambios de otras personas se revisan antes
  de aceptarlos, y cada firma se aprueba a mano.
- **Privacidad:** el programa no envía información a otros sistemas de la red si no lo pide quien lo usa o lo instala.
  Detalles: [privacidad](PRIVACIDAD.md).
- **Cambios en el sistema:** los programas pueden iniciarse con Windows (se puede desactivar), y Asómate Webcam pide permiso de
  administrador para añadir una regla del cortafuegos para la red local. [Cómo desinstalar](DESINSTALAR.md).
- **Avisar de un problema** con un archivo firmado: [abrir un aviso](https://github.com/Johnpunkpreem/asomate/issues).
