// Camera permission for Aronex AR, straight from AVFoundation.
// (Unity's Application.RequestUserAuthorization is compiled out when the game has no WebCamTexture,
//  so iOS never showed the prompt and the app never appeared under Settings > Camera.)
#import <AVFoundation/AVFoundation.h>

extern "C"
{
    // 0 = not asked yet, 1 = restricted, 2 = denied, 3 = allowed
    int AronexCameraStatus()
    {
        return (int)[AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeVideo];
    }

    void AronexRequestCamera()
    {
        [AVCaptureDevice requestAccessForMediaType:AVMediaTypeVideo completionHandler:^(BOOL granted) {}];
    }
}
