Phone-only extras, copied into the phone build's Gradle project by
Assets/Editor/PhoneBuild.cs (PhoneHandsGradle). Not under Assets, so the Quest and PC
builds never include them.

android/PhoneHands.java   MediaPipe hand landmarker bridge (Scripts/Desktop/PhoneHands.cs)
hand_landmarker.task      MediaPipe's hand model (about 7.5 MB), downloaded from
  https://storage.googleapis.com/mediapipe-models/hand_landmarker/hand_landmarker/float16/latest/hand_landmarker.task
