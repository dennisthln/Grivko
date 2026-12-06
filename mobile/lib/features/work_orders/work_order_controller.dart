import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../auth/auth_controller.dart';
import 'work_order_repository.dart';

final workOrderRepositoryProvider = Provider<WorkOrderRepository>(
    (ref) => WorkOrderRepository(ref.read(apiClientProvider)));

final workOrdersProvider = StateNotifierProvider<WorkOrdersController,
        AsyncValue<List<Map<String, dynamic>>>>(
    (ref) => WorkOrdersController(ref.read(workOrderRepositoryProvider)));

class WorkOrdersController
    extends StateNotifier<AsyncValue<List<Map<String, dynamic>>>> {
  WorkOrdersController(this._repository) : super(const AsyncValue.loading()) {
    load();
  }

  final WorkOrderRepository _repository;

  Future<void> load() async {
    state = const AsyncValue.loading();
    try {
      state = AsyncValue.data(await _repository.mine());
    } catch (error, stack) {
      state = AsyncValue.error(error, stack);
    }
  }
}
