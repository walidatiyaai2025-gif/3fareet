// AfareetHaptics — original Taptic Engine bridge for 3Fareet.
// Called from Afareet.Vehicle.Haptics via DllImport("__Internal").
// style: UIImpactFeedbackStyle raw values (0 light, 1 medium, 2 heavy,
// 3 soft, 4 rigid). type: UINotificationFeedbackType (0 success,
// 1 warning, 2 error). Generators are prepared ahead of impact so the
// Taptic Engine responds with minimal latency.
#import <UIKit/UIKit.h>

static UIImpactFeedbackGenerator *AfareetImpactGenerator(UIImpactFeedbackStyle style) {
    static NSMutableDictionary<NSNumber *, UIImpactFeedbackGenerator *> *generators;
    static dispatch_once_t onceToken;
    dispatch_once(&onceToken, ^{
        generators = [NSMutableDictionary dictionary];
    });
    NSNumber *key = @(style);
    UIImpactFeedbackGenerator *generator = generators[key];
    if (generator == nil) {
        generator = [[UIImpactFeedbackGenerator alloc] initWithStyle:style];
        generators[key] = generator;
    }
    return generator;
}

extern "C" {

void AfareetHapticsImpact(int style) {
    if (style < 0 || style > 4) style = 1;
    dispatch_async(dispatch_get_main_queue(), ^{
        UIImpactFeedbackGenerator *generator =
            AfareetImpactGenerator((UIImpactFeedbackStyle)style);
        [generator prepare];
        [generator impactOccurred];
    });
}

void AfareetHapticsNotification(int type) {
    if (type < 0 || type > 2) type = 0;
    dispatch_async(dispatch_get_main_queue(), ^{
        UINotificationFeedbackGenerator *generator =
            [[UINotificationFeedbackGenerator alloc] init];
        [generator prepare];
        [generator notificationOccurred:(UINotificationFeedbackType)type];
    });
}

} // extern "C"
